using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using OpenUtau.Core;
using OpenUtau.Core.Util;
using OpenUtauMobile.Helpers;
using OpenUtauMobile.Services.Dialogs;
using OpenUtauMobile.Storage;
using OpenUtauMobile.Themes.OpenUtauMobile.Runtime;
using OpenUtauMobile.Themes.OpenUtauMobile.Runtime.Platform;
using OpenUtauMobile.ViewModels;
using ReactiveUI;
using Serilog;

namespace OpenUtauMobile.Controls;

/// <summary>设置页中的主题卡片：逐项改色、DefaultLoid、背景图、导入与导出。</summary>
public class CustomThemeCard : UserControl
{
    private const string ThemeExtension = ".fxtheme";

    private readonly StackPanel _rows = new() { Spacing = 8 };

    public CustomThemeCard()
    {
        Slider opacity = new()
        {
            Minimum = 5,
            Maximum = 80,
            Value = Preferences.Default.ThemeBackgroundOpacity,
        };
        opacity.ValueChanged += (_, args) =>
        {
            Preferences.Default.ThemeBackgroundOpacity = (int)args.NewValue;
            Preferences.Save();
            MessageBus.Current.SendMessage(new ThemeChangedEvent());
        };

        StackPanel content = new() { Spacing = 12 };
        content.Children.Add(Title("Settings.Appearance.CustomTheme"));
        content.Children.Add(Buttons(PresetButtons()));
        content.Children.Add(_rows);
        content.Children.Add(Buttons(
            MakeButton("Settings.Appearance.CustomTheme.Import", ImportAsync),
            MakeButton("Settings.Appearance.CustomTheme.Export", ExportAsync)));
        content.Children.Add(Title("Settings.Appearance.Background"));
        content.Children.Add(Buttons(
            MakeButton("Settings.Appearance.Background.Choose", ChooseBackgroundAsync),
            MakeButton("Settings.Appearance.Background.Remove", () => SetBackground(string.Empty))));
        content.Children.Add(opacity);

        Border card = new() { Child = content };
        card.Classes.Add("SettingCard");
        Content = card;
        RebuildRows();
    }

    /// <summary>每个内置主题一个按钮。</summary>
    private Button[] PresetButtons()
    {
        Button[] buttons = new Button[CustomTheme.Presets.Length];
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            Button button = new() { Content = CustomTheme.Presets[index].Name };
            button.Classes.Add("tonal");
            button.Click += async (_, _) => await RunAsync(() =>
            {
                Apply(CustomTheme.FromPreset(index));
                return Task.CompletedTask;
            });
            buttons[index] = button;
        }

        return buttons;
    }

    private static TextBlock Title(string key)
    {
        TextBlock title = new() { Text = L.S(key) };
        title.Classes.Add("SettingItemTitle");
        return title;
    }

    private static WrapPanel Buttons(params Button[] buttons)
    {
        WrapPanel panel = new() { ItemSpacing = 8, LineSpacing = 8 };
        panel.Children.AddRange(buttons);
        return panel;
    }

    private static Button MakeButton(string key, Action action) => MakeButton(key, () =>
    {
        action();
        return Task.CompletedTask;
    });

    private static Button MakeButton(string key, Func<Task> action)
    {
        Button button = new() { Content = L.S(key) };
        button.Classes.Add("tonal");
        button.Click += async (_, _) => await RunAsync(action);
        return button;
    }

    private static async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "主题操作失败");
            ToastService.Enqueue(L.S("Common.UnexpectedError"));
        }
    }

    /// <summary>每个颜色项一行：名称与色块，点击色块打开取色器。</summary>
    private void RebuildRows()
    {
        _rows.Children.Clear();
        CustomTheme theme = CustomTheme.Current;
        foreach (string role in CustomTheme.Roles)
        {
            Button swatch = new()
            {
                Width = 56,
                Height = 32,
                Background = new SolidColorBrush(theme.Get(role)),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
            };
            swatch.Click += async (_, _) => await RunAsync(() => PickAsync(role));

            TextBlock label = new()
            {
                Text = L.S("Settings.Appearance.CustomTheme." + role),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid row = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(swatch, 1);
            row.Children.Add(label);
            row.Children.Add(swatch);
            _rows.Children.Add(row);
        }
    }

    private async Task PickAsync(string role)
    {
        CustomTheme theme = CustomTheme.Current;
        ThemeColorPickerDialogViewModel viewModel = new(theme.Get(role));
        string? result = await PopupService.Show<string?>(new ThemeColorPickerDialog(), viewModel);
        if (ThemeSeedResolver.TryNormalizeHex(result, out string hex))
        {
            theme.Colors[role] = hex;
            Apply(theme);
        }
    }

    /// <summary>保存主题并立即应用。</summary>
    private void Apply(CustomTheme theme)
    {
        Preferences.Default.ThemeCustomJson = theme.ToJson();
        Preferences.Default.ThemeColorMode = CustomTheme.Mode;
        Preferences.Save();
        MessageBus.Current.SendMessage(new CustomThemeAppliedEvent());
        ThemeManagerV2.ApplyGlobalTheme(LunaiThemes.CurrentSeed,
            Application.Current?.ActualThemeVariant ?? ThemeVariant.Default);
        RebuildRows();
    }

    private async Task ImportAsync()
    {
        string path = await FilePicker.PickSingleFileAsync(
            L.S("Settings.Appearance.CustomTheme.Import"), ["*" + ThemeExtension]);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        // 主题文件很小，过大的文件直接视为无效。
        if (new FileInfo(path).Length <= 64 * 1024 &&
            CustomTheme.TryParse(await File.ReadAllTextAsync(path), out CustomTheme? theme))
        {
            Apply(theme!);
        }
        else
        {
            ToastService.Enqueue(L.S("Settings.Appearance.CustomTheme.Invalid"));
        }
    }

    private async Task ExportAsync()
    {
        string path = await FilePicker.SaveFileAsync(
            L.S("Settings.Appearance.CustomTheme.Export"), ThemeExtension, "tema");
        if (!string.IsNullOrEmpty(path))
        {
            await File.WriteAllTextAsync(path, CustomTheme.Current.ToJson());
            ToastService.Enqueue(L.S("Settings.Appearance.CustomTheme.Exported"));
        }
    }

    private async Task ChooseBackgroundAsync()
    {
        string path = await FilePicker.PickSingleFileAsync(
            L.S("Settings.Appearance.Background.Choose"), ["*.png", "*.jpg", "*.jpeg", "*.webp"]);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        // 复制到应用数据目录，原文件被移动后背景仍然可用。
        string directory = Path.Combine(PathManager.Inst.DataPath, "Themes");
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, $"background-{DateTime.Now.Ticks}{Path.GetExtension(path)}");
        File.Copy(path, target);
        SetBackground(target);
    }

    private static void SetBackground(string path)
    {
        string previous = Preferences.Default.ThemeBackgroundPath;
        Preferences.Default.ThemeBackgroundPath = path;
        Preferences.Save();
        MessageBus.Current.SendMessage(new ThemeChangedEvent());
        if (previous != path && File.Exists(previous))
        {
            File.Delete(previous);
        }
    }
}
