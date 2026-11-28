using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ClipSnip;

/// <summary>定型文の追加・編集・削除・並び替えを行う画面</summary>
public partial class SnippetEditorWindow : FluentWindow
{
    private readonly SnippetStore _store;

    // ドラッグでの並び替え用
    private Point _dragStartPoint;
    private Snippet? _dragCandidate;

    public SnippetEditorWindow(SnippetStore store)
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);

        _store = store;
        SnippetList.ItemsSource = _store.Items;
        SnippetList.SelectionChanged += (_, _) => UpdateEditorState();
        SnippetList.PreviewMouseLeftButtonDown += OnListMouseDown;
        SnippetList.PreviewMouseMove += OnListMouseMove;
        SnippetList.Drop += OnListDrop;

        if (_store.Items.Count > 0)
        {
            SnippetList.SelectedIndex = 0;
        }
        UpdateEditorState();

        Closing += (_, _) =>
        {
            _store.RemoveEmpty();
            _store.Flush();
        };
    }

    /// <summary>指定の定型文を選んだ状態にする</summary>
    public void Select(Snippet snippet)
    {
        SnippetList.SelectedItem = snippet;
        SnippetList.ScrollIntoView(snippet);
    }

    private void UpdateEditorState()
    {
        bool hasSelection = SnippetList.SelectedItem is not null;
        EditorPanel.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
        NoSelectionText.Visibility = hasSelection ? Visibility.Collapsed : Visibility.Visible;
        DeleteButton.IsEnabled = hasSelection;
    }

    private void OnAddClicked(object sender, RoutedEventArgs e)
    {
        var snippet = _store.Add();
        SnippetList.SelectedItem = snippet;
        SnippetList.ScrollIntoView(snippet);
        TitleBox.Focus();
    }

    private async void OnDeleteClicked(object sender, RoutedEventArgs e)
    {
        if (SnippetList.SelectedItem is not Snippet snippet)
        {
            return;
        }

        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = "削除の確認",
            Content = $"「{snippet.DisplayTitle}」を削除しますか？",
            PrimaryButtonText = "削除",
            CloseButtonText = "キャンセル",
        };
        var result = await box.ShowDialogAsync();
        if (result != Wpf.Ui.Controls.MessageBoxResult.Primary)
        {
            return;
        }

        int index = SnippetList.SelectedIndex;
        _store.Remove(snippet);
        if (_store.Items.Count > 0)
        {
            SnippetList.SelectedIndex = Math.Clamp(index, 0, _store.Items.Count - 1);
        }
    }

    // ───────── ドラッグでの並び替え ─────────

    private void OnListMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        _dragCandidate = FindListBoxItem(e.OriginalSource as DependencyObject)?.DataContext as Snippet;
    }

    private void OnListMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null)
        {
            return;
        }
        var diff = e.GetPosition(null) - _dragStartPoint;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var dragged = _dragCandidate;
        _dragCandidate = null;
        DragDrop.DoDragDrop(SnippetList, dragged, DragDropEffects.Move);
    }

    private void OnListDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(Snippet)) is not Snippet dragged)
        {
            return;
        }
        var target = FindListBoxItem(e.OriginalSource as DependencyObject)?.DataContext as Snippet;
        int from = _store.Items.IndexOf(dragged);
        int to = target is null ? _store.Items.Count - 1 : _store.Items.IndexOf(target);
        _store.Move(from, to);
        SnippetList.SelectedItem = dragged;
    }

    private static ListBoxItem? FindListBoxItem(DependencyObject? d)
    {
        while (d is not null and not ListBoxItem)
        {
            d = d is Visual or Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return d as ListBoxItem;
    }
}
