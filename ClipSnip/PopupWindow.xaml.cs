using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using static ClipSnip.NativeMethods;

namespace ClipSnip;

/// <summary>ポップアップで開くタブ</summary>
public enum PopupTab
{
    History,
    Snippet,
}

public partial class PopupWindow : FluentWindow
{
    private static readonly CompareInfo JaCompare = CultureInfo.GetCultureInfo("ja-JP").CompareInfo;

    // 大文字小文字・全角半角・ひらがなカタカナの違いを無視して検索する
    private const CompareOptions SearchOptions =
        CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;

    private readonly HistoryStore _history;
    private readonly SnippetStore _snippets;
    private readonly ICollectionView _historyView;
    private readonly ICollectionView _snippetView;

    /// <summary>Alt+数字で選ばれ、Alt が離されるのを待っている項目</summary>
    private object? _pendingChoice;

    /// <summary>開く処理（表示〜前面化）の途中か。途中の非アクティブ化では閉じない</summary>
    private bool _isOpening;

    /// <summary>開く・閉じるたびに増やす番号。あとから動く処理が、古い表示に対するものかを見分ける</summary>
    private int _openVersion;

    /// <summary>今回の表示で、入力先の取り戻しを試したか（取り合いが続かないよう1回だけにする）</summary>
    private bool _focusRestoreTried;

    /// <summary>ポップアップを開く直前に前面にあったウィンドウ（貼り付け先）</summary>
    public IntPtr PreviousForegroundWindow { get; private set; }

    /// <summary>貼り付ける項目が選ばれたとき</summary>
    public event Action<object>? ItemChosen;

    /// <summary>定型文の編集が求められたとき（特定の定型文の ✏ なら、その定型文。右上の鉛筆なら null）</summary>
    public event Action<Snippet?>? EditSnippetsRequested;

    /// <summary>設定ボタンが押されたとき</summary>
    public event Action? SettingsRequested;

    /// <summary>ヘルプボタンが押されたとき</summary>
    public event Action? HelpRequested;

    public PopupWindow(HistoryStore history, SnippetStore snippets)
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
        ApplyBackgroundTint();
        ApplicationThemeManager.Changed += (_, _) => ApplyBackgroundTint();

        _history = history;
        _historyView = CollectionViewSource.GetDefaultView(_history.Items);
        _historyView.Filter = FilterHistory;
        _history.Items.CollectionChanged += (_, _) => UpdateEmptyState();

        // 編集画面の一覧と絞り込みが混ざらないよう、ポップアップ専用のビューを作る
        _snippets = snippets;
        _snippetView = new ListCollectionView(snippets.Items) { Filter = FilterSnippet };
        snippets.Items.CollectionChanged += (_, _) => UpdateEmptyState();

        Deactivated += OnDeactivated;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        SearchBox.TextChanged += (_, _) => RefreshList();
        HistoryTab.Checked += (_, _) => OnTabChanged();
        SnippetTab.Checked += (_, _) => OnTabChanged();
        OnTabChanged();
    }

    public PopupTab CurrentTab => SnippetTab.IsChecked == true ? PopupTab.Snippet : PopupTab.History;

    /// <summary>
    /// 指定タブでポップアップを開く。
    /// すでに同じタブで開いている場合は閉じる（トグル）。
    /// </summary>
    public void Toggle(PopupTab tab)
    {
        if (IsVisible && CurrentTab == tab)
        {
            HidePopup();
            return;
        }

        int version = ++_openVersion;
        _isOpening = true;
        _focusRestoreTried = false;
        try
        {
            SelectTab(tab);

            if (!IsVisible)
            {
                PreviousForegroundWindow = GetForegroundWindow();
                _pendingChoice = null;
                CancelAllDeleteConfirmations();
                MoveNearCursor();
                Show();
            }

            ForceActivate();
            SearchBox.Text = string.Empty;
            RefreshList();
            Keyboard.Focus(SearchBox);
        }
        finally
        {
            // 前面化に伴って届く通知を処理し終えてから、開く処理を終える
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => FinishOpening(version));
        }
    }

    /// <summary>開く処理を終える。前面や入力先を取れていなければ、1回だけ取り直す</summary>
    private void FinishOpening(int version)
    {
        if (version != _openVersion)
        {
            return; // この間に閉じられたか、開き直された
        }
        if (IsVisible && (!IsActive || GetForegroundWindow() != new WindowInteropHelper(this).Handle))
        {
            RestoreFocusOnce();
        }
        if (IsVisible && SearchBox.IsKeyboardFocusWithin)
        {
            SetHiraganaInput();
        }
        _isOpening = false;
    }

    /// <summary>
    /// 検索欄をひらがな入力にする。
    /// ローマ字入力／かな入力の区別（Roman）は、ユーザーの設定を変えないよう今の値を引き継ぐ。
    /// </summary>
    private static void SetHiraganaInput()
    {
        var ime = InputMethod.Current;
        ime.ImeState = InputMethodState.On;
        var roman = ime.ImeConversionMode & ImeConversionModeValues.Roman;
        ime.ImeConversionMode = ImeConversionModeValues.Native | ImeConversionModeValues.FullShape | roman;
    }

    /// <summary>
    /// 非アクティブになったとき、別のウィンドウが本当に前面になっていれば閉じる。
    /// 前面化のために入力をつないだ影響で、前面のまま非アクティブの通知だけが届くことがあるため、
    /// 通知だけでは閉じない。
    /// </summary>
    private async void OnDeactivated(object? sender, EventArgs e)
    {
        if (_isOpening || !IsVisible)
        {
            return;
        }

        int version = _openVersion;
        var hwnd = new WindowInteropHelper(this).Handle;

        // 切り替えの途中は前面のウィンドウが無い・まだ自分のままのことがあるため、少し待って確かめる
        for (int attempt = 0; attempt < 10; attempt++)
        {
            await Task.Delay(20);
            if (version != _openVersion || !IsVisible || IsActive)
            {
                return;
            }
            var foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != hwnd)
            {
                HidePopup();
                return;
            }
        }

        // 前面のままなのに入力を受け取れない状態なら、入力先を取り戻す
        if (GetForegroundWindow() == hwnd)
        {
            RestoreFocusOnce();
        }
    }

    private void RestoreFocusOnce()
    {
        if (_focusRestoreTried)
        {
            return;
        }
        _focusRestoreTried = true;
        ForceActivate();
        if (IsVisible)
        {
            Keyboard.Focus(SearchBox);
        }
    }

    /// <summary>画面上のクリック位置がポップアップの外なら閉じる</summary>
    public void HideIfOutside(int x, int y)
    {
        if (!IsVisible)
        {
            return;
        }
        var hwnd = new WindowInteropHelper(this).Handle;
        if (GetWindowRect(hwnd, out var r) && (x < r.Left || x >= r.Right || y < r.Top || y >= r.Bottom))
        {
            HidePopup();
        }
    }

    public void HidePopup()
    {
        if (IsVisible)
        {
            _openVersion++;
            _isOpening = false;
            Hide();
        }
    }

    // ───────── 一覧 ─────────

    private bool FilterHistory(object obj)
    {
        var query = SearchBox.Text;
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }
        // 検索中は画像を除き、テキストの内容で絞り込む
        return obj is HistoryItem { Kind: HistoryKind.Text, Text: { } text }
            && JaCompare.IndexOf(text, query.Trim(), SearchOptions) >= 0;
    }

    private bool FilterSnippet(object obj)
    {
        if (obj is not Snippet s || string.IsNullOrEmpty(s.Body))
        {
            return false; // 本文が空のものは貼り付けられないので出さない
        }
        var query = SearchBox.Text;
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }
        query = query.Trim();
        return JaCompare.IndexOf(s.Title, query, SearchOptions) >= 0
            || JaCompare.IndexOf(s.Body, query, SearchOptions) >= 0;
    }

    /// <summary>絞り込みをやり直し、先頭を選択する</summary>
    private void RefreshList()
    {
        (CurrentTab == PopupTab.History ? _historyView : _snippetView).Refresh();
        ItemsList.SelectedIndex = ItemsList.Items.Count > 0 ? 0 : -1;
        if (ItemsList.Items.Count > 0)
        {
            ItemsList.ScrollIntoView(ItemsList.Items[0]);
        }
        UpdateEmptyState();
    }

    private void UpdateEmptyState()
    {
        if (ItemsList.Items.Count > 0)
        {
            EmptyText.Visibility = Visibility.Collapsed;
            return;
        }

        if (!string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            EmptyText.Text = "見つかりませんでした";
        }
        else
        {
            EmptyText.Text = CurrentTab == PopupTab.History
                ? "履歴はまだありません\nテキストや画像をコピーすると\nここに表示されます"
                : "定型文はまだありません\n右上の鉛筆ボタンから登録できます";
        }
        EmptyText.Visibility = Visibility.Visible;
    }

    private void SelectTab(PopupTab tab)
    {
        if (tab == PopupTab.Snippet)
        {
            SnippetTab.IsChecked = true;
        }
        else
        {
            HistoryTab.IsChecked = true;
        }
    }

    private void OnTabChanged()
    {
        bool isHistory = CurrentTab == PopupTab.History;
        ItemsList.ItemsSource = isHistory ? _historyView : _snippetView;
        EditButton.Visibility = isHistory ? Visibility.Collapsed : Visibility.Visible;
        RefreshList();
        if (IsVisible)
        {
            Keyboard.Focus(SearchBox);
        }
    }

    // ───────── 操作 ─────────

    private void OnItemClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: { } item })
        {
            if (item is Snippet { IsConfirmingDelete: true })
            {
                return; // 削除の確認中はカードを押しても貼り付けない
            }
            Choose(item);
            e.Handled = true;
        }
    }

    private void OnDeleteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: HistoryItem item })
        {
            int index = ItemsList.SelectedIndex;
            _history.Remove(item);
            if (ItemsList.Items.Count > 0)
            {
                ItemsList.SelectedIndex = Math.Clamp(index, 0, ItemsList.Items.Count - 1);
            }
            Keyboard.Focus(SearchBox);
        }
        e.Handled = true;
    }

    private void OnEditClicked(object sender, RoutedEventArgs e)
    {
        HidePopup();
        EditSnippetsRequested?.Invoke(null);
    }

    private void OnSettingsClicked(object sender, RoutedEventArgs e)
    {
        HidePopup();
        SettingsRequested?.Invoke();
    }

    private void OnHelpClicked(object sender, RoutedEventArgs e)
    {
        HidePopup();
        HelpRequested?.Invoke();
    }

    /// <summary>履歴のテキストを定型文の末尾に追加する（ポップアップは開いたまま）</summary>
    private async void OnAddToSnippetsClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: HistoryItem { Kind: HistoryKind.Text, Text: { } text } item })
        {
            return;
        }
        item.Notice = _snippets.AddFromText(text) ? "定型文に追加しました" : "すでに定型文にあります";
        Keyboard.Focus(SearchBox);
        await Task.Delay(1500);
        item.Notice = null;
    }

    private void OnSnippetEditClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: Snippet snippet })
        {
            HidePopup();
            EditSnippetsRequested?.Invoke(snippet);
        }
    }

    private void OnSnippetDeleteClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: Snippet snippet })
        {
            CancelAllDeleteConfirmations();
            snippet.IsConfirmingDelete = true;
            Keyboard.Focus(SearchBox);
        }
    }

    private void OnSnippetDeleteConfirmClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: Snippet snippet })
        {
            int index = ItemsList.SelectedIndex;
            snippet.IsConfirmingDelete = false;
            _snippets.Remove(snippet);
            _snippets.Flush();
            if (ItemsList.Items.Count > 0)
            {
                ItemsList.SelectedIndex = Math.Clamp(index, 0, ItemsList.Items.Count - 1);
            }
            Keyboard.Focus(SearchBox);
        }
    }

    private void OnSnippetDeleteCancelClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: Snippet snippet })
        {
            snippet.IsConfirmingDelete = false;
            Keyboard.Focus(SearchBox);
        }
    }

    private void CancelAllDeleteConfirmations()
    {
        foreach (var s in _snippets.Items)
        {
            s.IsConfirmingDelete = false;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        switch (key)
        {
            case Key.Escape:
                HidePopup();
                e.Handled = true;
                return;

            case Key.Down:
                MoveSelection(+1);
                e.Handled = true;
                return;

            case Key.Up:
                MoveSelection(-1);
                e.Handled = true;
                return;

            case Key.Enter:
                if (ItemsList.SelectedItem is { } selected)
                {
                    Choose(selected);
                }
                e.Handled = true;
                return;
        }

        // Alt+1〜9：表示中の上から n 件目
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0)
        {
            int n = key switch
            {
                >= Key.D1 and <= Key.D9 => key - Key.D1 + 1,
                >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad1 + 1,
                _ => 0,
            };
            if (n > 0)
            {
                if (n <= ItemsList.Items.Count)
                {
                    Choose(ItemsList.Items[n - 1]);
                }
                e.Handled = true;
            }
        }
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        // Alt+数字で選んだ場合は、Alt が離されてから貼り付ける
        // （Alt が押されたまま Ctrl+V を送ると別の操作になってしまうため）
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool altReleased = key is Key.LeftAlt or Key.RightAlt || (Keyboard.Modifiers & ModifierKeys.Alt) == 0;
        if (_pendingChoice is { } item && altReleased)
        {
            _pendingChoice = null;
            ItemChosen?.Invoke(item);
        }
    }

    private void Choose(object item)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0)
        {
            _pendingChoice = item;
            return;
        }
        ItemChosen?.Invoke(item);
    }

    private void MoveSelection(int delta)
    {
        int count = ItemsList.Items.Count;
        if (count == 0)
        {
            return;
        }
        int index = Math.Clamp(ItemsList.SelectedIndex + delta, 0, count - 1);
        ItemsList.SelectedIndex = index;
        ItemsList.ScrollIntoView(ItemsList.Items[index]);
    }

    // ───────── 見た目・ウィンドウ制御 ─────────

    /// <summary>
    /// すりガラスの上に重ねる色。不透明度を上げるほど背景の影響が小さくなる。
    /// ライト：白っぽいグレー、ダーク：濃いグレー
    /// </summary>
    private void ApplyBackgroundTint()
    {
        var color = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark
            ? System.Windows.Media.Color.FromArgb(0xE6, 0x2B, 0x2B, 0x2B)
            : System.Windows.Media.Color.FromArgb(0xE6, 0xF3, 0xF3, 0xF3);
        RootBackground.Background = new System.Windows.Media.SolidColorBrush(color);
    }

    /// <summary>マウスカーソル付近に配置する（画面外にはみ出さないよう調整）</summary>
    private void MoveNearCursor()
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        if (!GetCursorPos(out var pt))
        {
            return;
        }

        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST), ref info))
        {
            return;
        }
        var work = info.rcWork;

        GetWindowRect(hwnd, out var rect);
        int w = rect.Right - rect.Left;
        int h = rect.Bottom - rect.Top;

        int x = pt.X;
        int y = pt.Y;
        if (x + w > work.Right) x = work.Right - w;
        if (y + h > work.Bottom) y = pt.Y - h; // 下に収まらなければカーソルの上側に出す
        x = Math.Max(work.Left, x);
        y = Math.Max(work.Top, y);

        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>
    /// 常駐アプリは通常、自分を前面に出せないため、
    /// 前面ウィンドウのスレッドに入力を一時的に接続してから前面化する。
    /// </summary>
    private void ForceActivate()
    {
        // 閉じたウィンドウを前面にすると、見えないまま入力を奪ってしまう
        if (!IsVisible)
        {
            return;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        var foreground = GetForegroundWindow();
        uint foregroundThread = GetWindowThreadProcessId(foreground, out _);
        uint currentThread = GetCurrentThreadId();

        if (foregroundThread != currentThread)
        {
            AttachThreadInput(foregroundThread, currentThread, true);
            SetForegroundWindow(hwnd);
            AttachThreadInput(foregroundThread, currentThread, false);
        }
        else
        {
            SetForegroundWindow(hwnd);
        }

        // それでも前面になれなかった場合：自分で入力を送ると前面化が許可されるため、
        // どのアプリでも使われない F24 キーを疑似的に押してから再試行する
        if (IsVisible && GetForegroundWindow() != hwnd)
        {
            keybd_event(VK_F24, 0, 0, UIntPtr.Zero);
            keybd_event(VK_F24, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            SetForegroundWindow(hwnd);
        }
        if (IsVisible)
        {
            Activate();
        }
    }
}
