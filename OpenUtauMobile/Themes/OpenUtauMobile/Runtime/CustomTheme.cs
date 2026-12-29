using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Avalonia.Media;
using OpenUtau.Core.Util;
using OpenUtauMobile.Themes.OpenUtauMobile.Runtime.Platform;

namespace OpenUtauMobile.Themes.OpenUtauMobile.Runtime;

/// <summary>用户自定义的完整主题，可导出为 JSON 文件分享。</summary>
public sealed class CustomTheme
{
    /// <summary>ThemeColorMode 中代表完整自定义主题的值。</summary>
    public const int Mode = 6;

    /// <summary>可编辑的颜色项，顺序即界面显示顺序。</summary>
    public static readonly string[] Roles =
        ["Background", "Surface", "Panel", "Text", "Notes", "Accent", "WhiteKey", "BlackKey"];

    /// <summary>内置主题。新增一个主题只需加一行：名称与按 <see cref="Roles"/> 顺序排列的颜色。</summary>
    public static readonly (string Name, string[] Colors)[] Presets =
    [
        // 背景、表面、面板、文字、音符、强调色、白键、黑键
        ("DefaultLoid", ["#161618", "#232326", "#1C1C1F", "#F2F2F2", "#F4B000", "#B9BABD", "#4A4C50", "#1C1D1F"]),
        ("Estilo SynthV", ["#363838", "#2E2E2E", "#262626", "#E4E4E4", "#79B035", "#B0E66E", "#B4B4B4", "#1E1E1E"]),
        ("Estilo Vocaloid 6", ["#333436", "#1C1D1F", "#111113", "#EDEDED", "#C21E55", "#3390C4", "#F4F4F4", "#050505"]),
        ("Estilo FreeLoid", ["#F4F7F6", "#FFFFFF", "#DFEAE8", "#17302D", "#0F9D8F", "#E46A4E", "#FFFFFF", "#D3E0DD"]),
    ];

    public string Name { get; set; } = "DefaultLoid";

    public Dictionary<string, string> Colors { get; set; } = [];

    /// <summary>按内置主题创建一份可编辑的副本。</summary>
    public static CustomTheme FromPreset(int index) => new()
    {
        Name = Presets[index].Name,
        Colors = Enumerable.Range(0, Roles.Length).ToDictionary(i => Roles[i], i => Presets[index].Colors[i]),
    };

    public static CustomTheme DefaultLoid() => FromPreset(0);

    /// <summary>当前保存的主题；没有保存或内容无效时返回 DefaultLoid。</summary>
    public static CustomTheme Current =>
        TryParse(Preferences.Default.ThemeCustomJson, out CustomTheme? theme) ? theme! : DefaultLoid();

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>解析主题文件；缺少任何颜色或格式错误时返回 false。</summary>
    public static bool TryParse(string? json, out CustomTheme? theme)
    {
        theme = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            CustomTheme? parsed = JsonSerializer.Deserialize<CustomTheme>(json);
            if (parsed?.Colors == null || Roles.Any(role => !parsed.Colors.TryGetValue(role, out string? hex) ||
                                                            !ThemeSeedResolver.TryNormalizeHex(hex, out _)))
            {
                return false;
            }

            theme = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public Color Get(string role) =>
        ThemeSeedResolver.TryParseHexSeed(Colors.GetValueOrDefault(role), out Color color)
            ? color
            : DefaultLoid().Get(role);

    /// <summary>按 LunaiThemes 调色板的 18 项顺序展开。</summary>
    public Color[] ToPalette()
    {
        Color background = Get("Background"), surface = Get("Surface"), panel = Get("Panel");
        Color text = Get("Text"), notes = Get("Notes"), accent = Get("Accent");
        Color notesContainer = Mix(background, notes, 0.3), accentContainer = Mix(background, accent, 0.3);
        return
        [
            background, surface, panel, Mix(panel, text, 0.08), text, Mix(text, background, 0.25),
            Mix(text, background, 0.5), Mix(panel, text, 0.15), notes, Ink(notes), notesContainer, text,
            accent, Ink(accent), accentContainer, text, Get("WhiteKey"), Get("BlackKey"),
        ];
    }

    /// <summary>在给定底色上选用黑色或白色文字。</summary>
    private static Color Ink(Color color) =>
        0.299 * color.R + 0.587 * color.G + 0.114 * color.B > 140
            ? Color.FromRgb(0x10, 0x10, 0x10)
            : Color.FromRgb(0xFF, 0xFF, 0xFF);

    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        (byte)Math.Round(from.R + (to.R - from.R) * amount),
        (byte)Math.Round(from.G + (to.G - from.G) * amount),
        (byte)Math.Round(from.B + (to.B - from.B) * amount));
}
