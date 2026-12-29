using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OpenUtau.Core.Util;
using OpenUtauMobile.Themes.OpenUtauMobile.Runtime;
using ReactiveUI;
using Serilog;

namespace OpenUtauMobile.Controls;

/// <summary>钢琴卷帘的用户背景图，不接收输入事件。</summary>
public class ThemeBackgroundImage : Image
{
    public ThemeBackgroundImage()
    {
        IsHitTestVisible = false;
        Stretch = Stretch.UniformToFill;
        ClipToBounds = true;
        MessageBus.Current.Listen<ThemeChangedEvent>().Subscribe(_ => Reload());
        Reload();
    }

    private string _path = string.Empty;

    private void Reload()
    {
        string path = Preferences.Default.ThemeBackgroundPath;
        Opacity = Math.Clamp(Preferences.Default.ThemeBackgroundOpacity, 5, 80) / 100.0;
        if (path == _path)
        {
            return;
        }

        _path = path;
        try
        {
            if (File.Exists(path))
            {
                // 限制解码宽度，避免大图占用过多内存。
                using FileStream stream = File.OpenRead(path);
                Source = Bitmap.DecodeToWidth(stream, 1600);
            }
            else
            {
                Source = null;
            }
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "无法读取背景图 {Path}", path);
            Source = null;
        }
    }
}
