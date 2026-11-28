using System.Windows;
using Wpf.Ui.Appearance;

namespace ClipSnip;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private KeyboardHook? _keyboardHook;
    private TrayIcon? _trayIcon;
    private PopupWindow? _popup;
    private HistoryStore? _history;
    private ClipboardMonitor? _clipboardMonitor;
    private SnippetStore? _snippets;
    private SnippetEditorWindow? _snippetEditor;
    private AppSettings _settings = new();
    private SettingsWindow? _settingsWindow;
    private HelpWindow? _helpWindow;

    /// <summary>この時刻までのクリップボード変更は自分が起こしたものとして記録しない</summary>
    private long _ignoreClipboardUntil;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 二重起動を防ぐ
        _singleInstanceMutex = new Mutex(true, "ClipSnip_SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            Shutdown();
            return;
        }

        ApplicationThemeManager.ApplySystemTheme();

        _settings = AppSettings.Load();

        _history = new HistoryStore();
        _history.Load();

        _snippets = new SnippetStore();
        _snippets.Load();

        _popup = new PopupWindow(_history, _snippets);
        _popup.ItemChosen += OnItemChosen;
        _popup.EditSnippetsRequested += OpenSnippetEditor;
        _popup.SettingsRequested += OpenSettings;
        _popup.HelpRequested += OpenHelp;

        _clipboardMonitor = new ClipboardMonitor();
        _clipboardMonitor.Changed += OnClipboardChanged;

        _keyboardHook = new KeyboardHook { IntervalMs = _settings.IntervalMs };
        _keyboardHook.DoubleTapped += key => Dispatcher.BeginInvoke(() => OnDoubleTapped(key));
        _keyboardHook.MouseButtonDown += (x, y) => Dispatcher.BeginInvoke(() => _popup?.HideIfOutside(x, y));
        _keyboardHook.Start();

        _trayIcon = new TrayIcon(
            onOpen: () => _popup.Toggle(PopupTab.History),
            onEditSnippets: () => OpenSnippetEditor(),
            onSettings: OpenSettings,
            onHelp: OpenHelp,
            onExit: ExitApp);
    }

    /// <summary>ヘルプ画面を開く（開いていれば前面に出す）</summary>
    private void OpenHelp()
    {
        if (_helpWindow is null)
        {
            _helpWindow = new HelpWindow(_settings);
            _helpWindow.Closed += (_, _) => _helpWindow = null;
            _helpWindow.Show();
        }
        if (_helpWindow.WindowState == WindowState.Minimized)
        {
            _helpWindow.WindowState = WindowState.Normal;
        }
        _helpWindow.Activate();
    }

    /// <summary>設定画面を開く（開いていれば前面に出す）</summary>
    private void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settings);
            _settingsWindow.SettingsChanged += () =>
            {
                if (_keyboardHook is not null)
                {
                    _keyboardHook.IntervalMs = _settings.IntervalMs;
                }
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        _settingsWindow.Activate();
    }

    /// <summary>定型文の編集画面を開く（開いていれば前面に出す）。target を指定するとその定型文を選んだ状態にする</summary>
    private void OpenSnippetEditor(Snippet? target = null)
    {
        if (_snippets is null)
        {
            return;
        }
        if (_snippetEditor is null)
        {
            _snippetEditor = new SnippetEditorWindow(_snippets);
            _snippetEditor.Closed += (_, _) => _snippetEditor = null;
            _snippetEditor.Show();
        }
        if (_snippetEditor.WindowState == WindowState.Minimized)
        {
            _snippetEditor.WindowState = WindowState.Normal;
        }
        if (target is not null)
        {
            _snippetEditor.Select(target);
        }
        _snippetEditor.Activate();
    }

    private void OnDoubleTapped(TapKey key)
    {
        // どのキーでどちらを開くかは設定に従う（初期値：Ctrl×2 で履歴、Shift×2 で定型文）
        if (key == _settings.HistoryKey)
        {
            _popup?.Toggle(PopupTab.History);
        }
        else if (key == _settings.SnippetKey)
        {
            _popup?.Toggle(PopupTab.Snippet);
        }
    }

    /// <summary>コピーされたら履歴に記録する</summary>
    private async void OnClipboardChanged()
    {
        if (Environment.TickCount64 < _ignoreClipboardUntil || _history is null)
        {
            return;
        }

        // コピー元アプリが書き込みを終えるのを少し待つ
        await Task.Delay(100);

        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                var content = ClipboardService.Read();
                if (content?.Text is { } text)
                {
                    _history.AddText(text);
                }
                else if (content?.Png is { } png)
                {
                    _history.AddImage(png, content.Width, content.Height);
                }
                return;
            }
            catch (Exception ex) when (ClipboardService.IsBusyError(ex))
            {
                // ほかのアプリがクリップボードを使用中 → 少し待って再試行
                await Task.Delay(100);
            }
        }
    }

    /// <summary>ポップアップで選ばれた項目を貼り付ける</summary>
    private async void OnItemChosen(object item)
    {
        if (_popup is null || _history is null)
        {
            return;
        }

        var target = _popup.PreviousForegroundWindow;
        _popup.HidePopup();

        try
        {
            // 自分で入れた内容は履歴に新規記録しない（定型文は履歴に残さない）
            _ignoreClipboardUntil = Environment.TickCount64 + 500;
            switch (item)
            {
                case HistoryItem historyItem:
                    ClipboardService.Set(historyItem);
                    _history.MoveToTop(historyItem);
                    break;
                case Snippet snippet:
                    ClipboardService.SetText(snippet.Body);
                    break;
                default:
                    return;
            }
        }
        catch (Exception)
        {
            return; // クリップボードに入れられなかったら貼り付けない
        }

        await PasteService.PasteToAsync(target);
    }

    private void ExitApp()
    {
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _snippets?.Flush();
        _keyboardHook?.Dispose();
        _clipboardMonitor?.Dispose();
        _trayIcon?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
