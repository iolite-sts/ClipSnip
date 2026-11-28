using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ClipSnip;

/// <summary>設定画面。変更はその場で反映・保存する</summary>
public partial class SettingsWindow : FluentWindow
{
    private static readonly TapKey[] KeyChoices = { TapKey.Ctrl, TapKey.Shift, TapKey.Alt };

    private readonly AppSettings _settings;
    private bool _updating;

    /// <summary>設定が変わったとき</summary>
    public event Action? SettingsChanged;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
        _settings = settings;

        foreach (var key in KeyChoices)
        {
            HistoryKeyBox.Items.Add(key.ToString());
            SnippetKeyBox.Items.Add(key.ToString());
        }

        LoadValues();

        HistoryKeyBox.SelectionChanged += (_, _) => OnKeyChanged(isHistory: true);
        SnippetKeyBox.SelectionChanged += (_, _) => OnKeyChanged(isHistory: false);
        IntervalSlider.ValueChanged += (_, _) => OnIntervalChanged();
        AutoStartSwitch.Checked += (_, _) => OnAutoStartChanged();
        AutoStartSwitch.Unchecked += (_, _) => OnAutoStartChanged();
    }

    private void LoadValues()
    {
        _updating = true;
        HistoryKeyBox.SelectedIndex = Array.IndexOf(KeyChoices, _settings.HistoryKey);
        SnippetKeyBox.SelectedIndex = Array.IndexOf(KeyChoices, _settings.SnippetKey);
        IntervalSlider.Value = _settings.IntervalMs;
        IntervalText.Text = $"{_settings.IntervalMs / 1000.0:0.00} 秒";
        AutoStartSwitch.IsChecked = AppSettings.AutoStart;
        _updating = false;
    }

    private void OnKeyChanged(bool isHistory)
    {
        if (_updating || HistoryKeyBox.SelectedIndex < 0 || SnippetKeyBox.SelectedIndex < 0)
        {
            return;
        }

        var newHistory = KeyChoices[HistoryKeyBox.SelectedIndex];
        var newSnippet = KeyChoices[SnippetKeyBox.SelectedIndex];

        // 同じキーになったら、もう一方に元のキーを入れて入れ替える
        if (newHistory == newSnippet)
        {
            if (isHistory)
            {
                newSnippet = _settings.HistoryKey;
            }
            else
            {
                newHistory = _settings.SnippetKey;
            }
        }

        _settings.HistoryKey = newHistory;
        _settings.SnippetKey = newSnippet;
        SaveAndNotify();
        LoadValues();
    }

    private void OnIntervalChanged()
    {
        if (_updating)
        {
            return;
        }
        _settings.IntervalMs = (int)IntervalSlider.Value;
        IntervalText.Text = $"{_settings.IntervalMs / 1000.0:0.00} 秒";
        SaveAndNotify();
    }

    private void OnAutoStartChanged()
    {
        if (_updating)
        {
            return;
        }
        try
        {
            AppSettings.AutoStart = AutoStartSwitch.IsChecked == true;
        }
        catch (Exception)
        {
            // 登録できなかったら実際の状態に戻す
        }
        LoadValues();
    }

    private void SaveAndNotify()
    {
        try
        {
            _settings.Save();
        }
        catch (Exception)
        {
            // 保存に失敗しても、今回の起動中は反映されたまま動く
        }
        SettingsChanged?.Invoke();
    }
}
