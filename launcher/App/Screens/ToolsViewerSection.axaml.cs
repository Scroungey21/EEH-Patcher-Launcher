// FILE: launcher/App/Screens/ToolsViewerSection.axaml.cs
// WHAT: Pages, filters and previews extracted textures, disposing stale images after each selection or folder change.
// ROLE: Screens
// TALKS TO: launcher/App/Design/ImageBytes.cs, launcher/App/Screens/ToolsViewerSection.axaml, launcher/App/Screens/ToolsWording.cs, launcher/Core/Actions/AssetViewerActions.cs, launcher/Core/Shapes/ExtractedItem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ToolsViewerSection : UserControl
{
    private const int PageSize = 120;
    private const int ThumbnailWidth = 224;
    private const int PreviewWidth = 2048;
    private readonly List<Bitmap> thumbnails = [];
    private IReadOnlyList<ExtractedItem> textures = [];
    private string? folder;
    private int pageVersion;
    private int selectionVersion;
    private int folderVersion;

    public Func<string?, IReadOnlyList<ExtractedItem>> ListAction { get; set; } = AssetViewerActions.ReadExtractedList;
    public Func<string, string, byte[]?> ImageAction { get; set; } = AssetViewerActions.ReadExtractedImage;
    public Func<string, string?, bool> ShowAction { get; set; } = AssetViewerActions.ShowExtracted;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ToolsViewerSection()
    {
        InitializeComponent();
        Filter.TextChanged += async (_, _) => await ResetTiles();
        LoadMore.Click += async (_, _) => await AddPage();
        Tiles.SelectionChanged += async (_, _) => await PreviewSelection();
        ShowFile.Click += async (_, _) => await ShowSelection();
        SizeChanged += (_, _) => ArrangePreview();
        KeyDown += (_, args) => FocusGridOnEscape(args);
        DetachedFromVisualTree += (_, _) => ClearResources();
    }

    public async Task LoadAsync(string? path)
    {
        int version = ++folderVersion;
        var items = await Task.Run(() => ListAction(path));
        if (version != folderVersion)
        {
            return;
        }
        folder = path;
        textures = items;
        ViewerTitle.Text = items.Count == 0 ? "Textures" : $"Textures ({items.Count})";
        ViewerContent.IsVisible = items.Count > 0;
        ViewerEmpty.IsVisible = items.Count == 0;
        await ResetTiles();
    }

    private async Task ResetTiles()
    {
        ReleaseTiles();
        await AddPage();
    }

    private async Task AddPage()
    {
        if (folder is not { } path)
        {
            return;
        }
        int version = pageVersion;
        int first = Tiles.Items.Count;
        string filter = Filter.Text?.Trim() ?? "";
        var matches = textures.Where(item => item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        LoadMore.IsVisible = false;
        foreach (ExtractedItem item in matches.Skip(first).Take(PageSize))
        {
            Bitmap? image = await Task.Run(() => ReadBitmap(path, item, ThumbnailWidth));
            if (version != pageVersion)
            {
                image?.Dispose();
                return;
            }
            AddTile(item, image);
        }
        LoadMore.IsVisible = Tiles.Items.Count < matches.Length;
    }

    private void AddTile(ExtractedItem item, Bitmap? image)
    {
        if (image is not null)
        {
            thumbnails.Add(image);
        }
        var label = new TextBlock { Text = item.Name, TextTrimming = TextTrimming.CharacterEllipsis, Classes = { "item-sub" } };
        var contents = new StackPanel { Spacing = 4 };
        contents.Children.Add(new Image { Source = image, Height = 74, Stretch = Stretch.Uniform });
        contents.Children.Add(label);
        var tile = new ListBoxItem { Tag = item, Content = contents, Width = 112, Classes = { "texture-tile" } };
        AutomationProperties.SetName(tile, $"{item.Name}, {item.Width} by {item.Height}");
        Tiles.Items.Add(tile);
    }

    private async Task PreviewSelection()
    {
        int version = ++selectionVersion;
        ReplacePicture(null);
        Preview.IsVisible = Tiles.SelectedItem is ListBoxItem { Tag: ExtractedItem };
        if (folder is not { } path || Tiles.SelectedItem is not ListBoxItem { Tag: ExtractedItem item })
        {
            return;
        }
        Caption.Text = item.Name;
        Details.Text = $"{item.Width} × {item.Height} · {item.Format} · {item.Source} · Path ID {item.PathId}";
        ShowFile.IsEnabled = false;
        Bitmap? bitmap = await Task.Run(() => ReadBitmap(path, item, PreviewWidth));
        if (version != selectionVersion)
        {
            bitmap?.Dispose();
            return;
        }
        ReplacePicture(bitmap);
        ShowFile.IsEnabled = bitmap is not null;
        if (bitmap is null)
        {
            Details.Text = ToolsWording.NoPreview;
        }
    }

    private Bitmap? ReadBitmap(string path, ExtractedItem item, int limit) =>
        ImageBytes.Decode(ImageAction(path, item.RelativePath), item.Width is int width && width > limit ? limit : null);

    private void ReplacePicture(Bitmap? bitmap)
    {
        IDisposable? previous = Picture.Source as IDisposable;
        Picture.Source = bitmap;
        previous?.Dispose();
    }

    private async Task ShowSelection()
    {
        if (folder is { } path && Tiles.SelectedItem is ListBoxItem { Tag: ExtractedItem item } &&
            !await Task.Run(() => ShowAction(path, item.RelativePath)))
        {
            Details.Text = "The texture's folder could not be opened.";
        }
    }

    private void ArrangePreview()
    {
        bool beside = Bounds.Width >= 1100;
        ViewerContent.ColumnDefinitions = new ColumnDefinitions(beside ? "*,340" : "*");
        Grid.SetRow(Preview, beside ? 0 : 1);
        Grid.SetColumn(Preview, beside ? 1 : 0);
        Preview.Margin = beside ? new Thickness(16, 0, 0, 0) : new Thickness(0, 12, 0, 0);
    }

    private void FocusGridOnEscape(KeyEventArgs args)
    {
        if (args.Key == Key.Escape && Preview.IsVisible)
        {
            (Tiles.SelectedItem as ListBoxItem)?.Focus();
            args.Handled = true;
        }
    }

    private void ClearResources()
    {
        folderVersion++;
        ReleaseTiles();
    }

    private void ReleaseTiles()
    {
        pageVersion++;
        selectionVersion++;
        Tiles.Items.Clear();
        foreach (Bitmap image in thumbnails)
        {
            image.Dispose();
        }
        thumbnails.Clear();
        ReplacePicture(null);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Loaded or refreshed from the Tools destination.
}
