using System.Diagnostics;
using System.IO;
using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ClipSnip;

/// <summary>使い方の説明画面</summary>
public partial class HelpWindow : FluentWindow
{
    private static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipSnip");

    private readonly AppSettings _settings;

    public HelpWindow(AppSettings settings)
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
        _settings = settings;

        DataDirText.Text = DataDir;
        UpdateKeyTexts();
        // 設定でキーが変わっても、ヘルプを前面にしたときに最新の表示にする
        Activated += (_, _) => UpdateKeyTexts();
    }

    private void UpdateKeyTexts()
    {
        HistoryKeyText.Text = $"{_settings.HistoryKey} を2回連続押し";
        SnippetKeyText.Text = $"{_settings.SnippetKey} を2回連続押し";
    }

    private void OnOpenFolderClicked(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(DataDir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataDir}\"") { UseShellExecute = true });
    }
}
