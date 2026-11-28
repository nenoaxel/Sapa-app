// File shelf: drag files onto the island and it holds on to them (as links to the files,
// nothing is copied); drag them back out into any folder, email or chat later.
// The list is kept in shelf.txt so it survives restarts.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shapes = System.Windows.Shapes;
using WinForms = System.Windows.Forms;

partial class Island
{
    const int ShelfPage = 6;
    const int ShelfMax = 10;
    readonly List<string> shelf = new List<string>();
    readonly Dictionary<string, ImageSource> shelfIcons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
    static readonly string ShelfFile = Path.Combine(IslandSettings.DataDir, "shelf.txt");

    TextBlock ShCount, ShHint, ShSub;
    Button ShClear;
    Shapes.Rectangle ShFrame;
    StackPanel ShEmpty;
    WrapPanel ShItems;
    bool shelfDragOut;
    static readonly SolidColorBrush FrameIdle = Frozen(Color.FromArgb(0x40, 255, 255, 255));

    void BuildShelf()
    {
        ShCount = F<TextBlock>("ShCount"); ShHint = F<TextBlock>("ShHint"); ShSub = F<TextBlock>("ShSub");
        ShClear = F<Button>("ShClear"); ShFrame = F<Shapes.Rectangle>("ShFrame");
        ShEmpty = F<StackPanel>("ShEmpty"); ShItems = F<WrapPanel>("ShItems");
        ShCount.Foreground = subBrush; ShSub.Foreground = subBrush;
        ShClear.Click += delegate { shelf.Clear(); SaveShelf(); RenderShelf(); };

        try
        {
            if (File.Exists(ShelfFile))
                foreach (var line in File.ReadAllLines(ShelfFile))
                    if (line.Trim() != "" && Exists(line.Trim())) shelf.Add(line.Trim());
        }
        catch { }

        // dropping onto the island (also onto the small pill: it opens to the shelf)
        IslandBorder.AllowDrop = true;
        IslandBorder.DragEnter += ShelfDragOver;
        IslandBorder.DragOver += ShelfDragOver;
        IslandBorder.DragLeave += delegate { ShelfHighlight(false); leaveTimer.Start(); };
        IslandBorder.Drop += delegate (object s, DragEventArgs e)
        {
            ShelfHighlight(false);
            e.Handled = true;
            if (shelfDragOut) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null) Safe(() => AddToShelf(files));
            leaveTimer.Start();
        };
        RenderShelf();
    }

    void ShelfDragOver(object s, DragEventArgs e)
    {
        e.Handled = true;
        if (shelfDragOut || !e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.None; return; }
        e.Effects = DragDropEffects.Copy;
        leaveTimer.Stop();
        if (!isExpanded) Expand();
        if (page != ShelfPage) ShowPage(ShelfPage);
        ShelfHighlight(true);
    }

    bool shelfLit;

    void ShelfHighlight(bool on)
    {
        if (on == shelfLit) return;
        shelfLit = on;
        ShFrame.Stroke = on ? (Brush)accent : FrameIdle;
        ShFrame.Fill = on ? new SolidColorBrush(Color.FromArgb(0x22, accent.Color.R, accent.Color.G, accent.Color.B)) : new SolidColorBrush(Color.FromArgb(0x08, 255, 255, 255));
        if (shelf.Count == 0) ShHint.Text = on ? "Let go to keep it here" : "Drop files here";
    }

    static bool Exists(string p) { return File.Exists(p) || Directory.Exists(p); }

    void AddToShelf(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (!Exists(p)) continue;
            shelf.RemoveAll(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
            shelf.Add(p);
        }
        while (shelf.Count > ShelfMax) shelf.RemoveAt(0);   // oldest falls off (the file itself is untouched)
        SaveShelf();
        RenderShelf();
    }

    void RemoveFromShelf(string p)
    {
        shelf.Remove(p);
        SaveShelf();
        RenderShelf();
    }

    void SaveShelf()
    {
        try { File.WriteAllLines(ShelfFile, shelf); } catch { }
    }

    void RenderShelf()
    {
        shelf.RemoveAll(p => !Exists(p));
        ShItems.Children.Clear();
        ShEmpty.Visibility = shelf.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShClear.Visibility = shelf.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ShCount.Text = shelf.Count == 0 ? "" : shelf.Count == 1 ? "1 item" : shelf.Count + " items";
        if (shelf.Count == 0) ShHint.Text = "Drop files here";
        var missing = new List<string>();
        // newest first
        for (int i = shelf.Count - 1; i >= 0; i--)
        {
            ShItems.Children.Add(NewShelfTile(shelf[i]));
            if (!shelfIcons.ContainsKey(shelf[i])) missing.Add(shelf[i]);
        }
        if (missing.Count > 0) LoadShelfIcons(missing);
    }

    FrameworkElement NewShelfTile(string path)
    {
        string name = Path.GetFileName(path.TrimEnd('\\'));
        if (name == "") name = path;
        var img = new Image { Width = 30, Height = 30, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
        ImageSource icon;
        if (shelfIcons.TryGetValue(path, out icon)) img.Source = icon;
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var label = new TextBlock
        {
            Text = name, FontSize = 10.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0), MaxWidth = 60
        };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(img);
        stack.Children.Add(label);

        var remove = new Button
        {
            Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 8,
            Width = 16, Height = 16, Padding = new Thickness(0), Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x3A, 0x3A, 0x3E)), BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 1, 0), Cursor = Cursors.Hand, Focusable = false, Visibility = Visibility.Hidden,
            ToolTip = "Remove from shelf"
        };
        remove.Template = RoundButtonTemplate();
        remove.Click += delegate { Safe(() => RemoveFromShelf(path)); };

        var grid = new Grid();
        grid.Children.Add(stack);
        grid.Children.Add(remove);
        var tile = new Border
        {
            Width = 72, Height = 56, CornerRadius = new CornerRadius(10), Margin = new Thickness(1, 1, 1, 1),
            Background = Brushes.Transparent, Child = grid, Cursor = Cursors.Hand,
            ToolTip = path + "\nDrag out to use it · double-click to open"
        };
        var hover = new SolidColorBrush(Color.FromArgb(0x1F, 255, 255, 255));
        tile.MouseEnter += delegate { tile.Background = hover; remove.Visibility = Visibility.Visible; };
        tile.MouseLeave += delegate { tile.Background = Brushes.Transparent; remove.Visibility = Visibility.Hidden; };

        // press + move = drag the file out; this also keeps the press from turning into a page swipe
        Point? down = null;
        tile.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject && IsInside((DependencyObject)e.OriginalSource, remove)) return;
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                down = null;
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
                return;
            }
            down = e.GetPosition(tile);
        };
        tile.MouseLeftButtonUp += delegate { down = null; };
        tile.MouseMove += delegate (object s, MouseEventArgs e)
        {
            if (down == null || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(tile);
            if (Math.Abs(p.X - down.Value.X) < 5 && Math.Abs(p.Y - down.Value.Y) < 5) return;
            down = null;
            Safe(() => DragOut(tile, path));
        };
        return tile;
    }

    void DragOut(FrameworkElement tile, string path)
    {
        if (!Exists(path)) { RenderShelf(); return; }
        shelfDragOut = true;
        tile.Opacity = 0.4;
        try
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            DragDrop.DoDragDrop(tile, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        finally
        {
            shelfDragOut = false;
            tile.Opacity = 1;
        }
        // if it was moved somewhere, the shelf entry follows it out; a copy stays on the shelf
        if (!Exists(path)) RemoveFromShelf(path);
        leaveTimer.Start();
    }

    static bool IsInside(DependencyObject el, DependencyObject ancestor)
    {
        while (el != null)
        {
            if (el == ancestor) return true;
            el = el is Visual || el is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(el) : LogicalTreeHelper.GetParent(el);
        }
        return false;
    }

    static ControlTemplate roundTpl;

    static ControlTemplate RoundButtonTemplate()
    {
        if (roundTpl != null) return roundTpl;
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        roundTpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        roundTpl.Seal();
        return roundTpl;
    }

    // Explorer-style thumbnails (photos, videos, PDFs) or file icons, made on a background thread
    void LoadShelfIcons(List<string> paths)
    {
        var t = new Thread(() =>
        {
            foreach (var p in paths)
            {
                ImageSource src = null;
                try { src = ShellThumb.Get(p, 64); } catch { }
                if (src == null) continue;
                string path = p;
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    shelfIcons[path] = src;
                    RenderShelf();
                }));
            }
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    bool CursorOverIsland()
    {
        try
        {
            if (!IslandBorder.IsVisible) return false;
            var a = IslandBorder.PointToScreen(new Point(0, 0));
            var b = IslandBorder.PointToScreen(new Point(IslandBorder.ActualWidth, IslandBorder.ActualHeight));
            var c = WinForms.Cursor.Position;
            return c.X >= a.X && c.X <= b.X && c.Y >= a.Y && c.Y <= b.Y;
        }
        catch { return false; }
    }
}

static class ShellThumb
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
    }

    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFO
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        public int c0, c1, c2;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, ref BITMAP bm);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFO bi, uint usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    public static BitmapSource Get(string path, int size)
    {
        IShellItemImageFactory f;
        SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out f);
        IntPtr hbm;
        int hr = f.GetImage(new SIZE { cx = size, cy = size }, 0, out hbm);   // thumbnail if there is one, else the icon
        Marshal.ReleaseComObject(f);
        if (hr != 0 || hbm == IntPtr.Zero) return null;
        try
        {
            var bm = new BITMAP();
            GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), ref bm);
            int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
            if (w <= 0 || h <= 0) return null;
            var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            var px = new byte[w * h * 4];
            IntPtr dc = GetDC(IntPtr.Zero);
            int got = GetDIBits(dc, hbm, 0, (uint)h, px, ref bi, 0);
            ReleaseDC(IntPtr.Zero, dc);
            if (got == 0) return null;
            // photo thumbnails come without alpha: make them opaque
            bool anyAlpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
            src.Freeze();
            return src;
        }
        finally { DeleteObject(hbm); }
    }
}
