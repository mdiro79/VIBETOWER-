using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace VibeTower;

internal sealed partial class App
{
    private int collectionImports;

    public void OpenCollection(string section, CollectionWindow? parent = null, Card? select = null)
    {
        if (switchingStorage) return;
        if (parent is null && collections.FirstOrDefault(x => x.Section == section) is { } open)
        {
            open.Window.Activate();
            return;
        }
        var child = new CollectionWindow(this, library, section);
        collections.Add(child);
        child.Window.Closed += (_, _) => collections.Remove(child);
        int slot = Enumerable.Range(1, int.MaxValue).First(n => !collections.Any(x => x.Section == section && x.Slot == n));
        var peer = parent ?? collections.LastOrDefault(x => x != child && x.Section is "Skills" or "Prompts");
        child.Show(launcher, slot, peer, select);
    }

    public void UpdateCollections(string section, CollectionWindow initiator)
    {
        foreach (var collection in collections.Where(x => x.Section == section && x != initiator).ToArray())
            collection.Refresh();
    }

    public async Task Attach(string section, Card item, string[] sources)
    {
        if (collectionImports > 0) throw new IOException("Another import is in progress.");
        collectionImports++;
        try
        {
            foreach (string source in sources)
                await library.Import(section, item, source);
        }
        finally { collectionImports--; }
    }

    public bool IsImporting => collectionImports > 0;
}

internal sealed class CollectionWindow
{
    public string Section { get; }
    public int Slot { get; private set; }
    public Window Window => panel.Window;
    private readonly App owner;
    private readonly Library library;
    private readonly PanelWindow panel;
    private readonly TextBox search;
    private readonly ListBox categories;
    private readonly ListBox list;
    private readonly Grid main;
    private readonly Border editor;
    private readonly TextBlock status;
    private readonly Action<string> markWindowColor;
    private readonly DispatcherTimer saves = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private readonly DispatcherTimer layoutSaves = new() { Interval = TimeSpan.FromMilliseconds(280) };
    private bool refreshing;
    private bool dirty;
    private bool layoutDirty;
    private bool showing;
    private string windowColor = "";
    private Card? current;
    private string LayoutKey => $"{Section}:{Slot}";
    private string Kind => Section == "Skills" ? "skill" : Section == "Prompts" ? "prompt" : "idea";

    public CollectionWindow(App owner, Library library, string section)
    {
        Section = section;
        this.owner = owner;
        this.library = library;
        var title = section;
        panel = new PanelWindow(title, section == "Ideas" ? 525 : 490, 436, AddWindow,
            icon: section == "Skills" ? "skills" : section == "Prompts" ? "prompt" : "ideas");
        status = Ui.Label("", 11);
        status.Margin = new Thickness(5, 0, 0, 0);
        var palette = Palette(windowColor, color => { windowColor = color; panel.Tint(color); DelayLayout(); }, "Window color",
            out markWindowColor);
        var paletteIcon = GlassStyle.Icon("palette", 17);
        paletteIcon.Margin = new Thickness(3, 0, 6, 0);
        var footer = Ui.Row(paletteIcon, Ui.Label("Background", 11, true), palette);
        footer.Margin = new Thickness(12, 1, 8, 10);
        DockPanel.SetDock(footer, Dock.Bottom);
        DockPanel.SetDock(status, Dock.Bottom);
        panel.Contents.Children.Add(footer);
        panel.Contents.Children.Add(status);

        search = Ui.Text(hint: $"Search {section.ToLowerInvariant()}");
        var toolbar = new DockPanel { Margin = new Thickness(10, 4, 10, 5) };
        var add = Ui.Button($"Add {Kind}", () => AddItem(), primary: true);
        var addIcon = GlassStyle.Icon("plus", 14, Ui.Ink);
        addIcon.Margin = new Thickness(0, 0, 5, 0);
        add.Content = Ui.Row(addIcon, Ui.Label($"Add {Kind}", 13, true));
        DockPanel.SetDock(add, Dock.Right);
        toolbar.Children.Add(add);
        toolbar.Children.Add(Ui.Search(search, $"Search {Section.ToLowerInvariant()}"));
        DockPanel.SetDock(toolbar, Dock.Top);
        panel.Contents.Children.Add(toolbar);
        main = new Grid { Margin = new Thickness(9, 0, 9, 2) };
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(section == "Skills" ? 2.2 : 2, GridUnitType.Star), MinWidth = 100 });
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(section == "Skills" ? 2.8 : 3, GridUnitType.Star) });
        var sidebar = new DockPanel { Margin = new Thickness(0, 0, 6, 0) };
        categories = new ListBox { ItemContainerStyle = MenuItemStyle(), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, MaxHeight = 139, Margin = new Thickness(3, 0, 3, 3) };
        System.Windows.Automation.AutomationProperties.SetName(categories, "Filter by category");
        ScrollViewer.SetHorizontalScrollBarVisibility(categories, ScrollBarVisibility.Disabled);
        DockPanel.SetDock(categories, section == "Ideas" ? Dock.Top : Dock.Bottom);
        sidebar.Children.Add(categories);
        list = new ListBox { ItemContainerStyle = MenuItemStyle(), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ui.Ink,
            HorizontalContentAlignment = HorizontalAlignment.Stretch };
        System.Windows.Automation.AutomationProperties.SetName(list, section);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        if (section is "Skills" or "Ideas")
            list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        VirtualizingPanel.SetIsVirtualizing(list, section == "Prompts");
        sidebar.Children.Add(list);
        main.Children.Add(new Border { Child = sidebar, CornerRadius = new CornerRadius(12),
            Background = Ui.Brush(Ui.Dark ? "#6012132A" : "#4CFFFFFF"),
            BorderBrush = Ui.Brush(Ui.Dark ? "#618D80C5" : "#B6FFFFFF"), BorderThickness = new Thickness(1) });
        editor = new Border { CornerRadius = new CornerRadius(12), Background = Ui.Brush(Ui.Dark ? "#30395891" : "#78FFFFFF"),
            BorderThickness = new Thickness(1), BorderBrush = Ui.Brush(Ui.Dark ? "#806FA3" : "#E3DAF9") };
        Grid.SetColumn(editor, 1);
        main.Children.Add(editor);
        panel.Contents.Children.Add(main);
        search.TextChanged += (_, _) => { Persian(search); FillList(); };
        categories.SelectionChanged += (_, _) => FillList();
        list.SelectionChanged += (_, _) =>
        {
            if (refreshing) return;
            Commit();
            current = ((ListBoxItem?)list.SelectedItem)?.Tag as Card;
            Edit();
        };
        Ui.FileDrop(main, files =>
        {
            if (Section == "Skills")
            {
                ImportSkills(files);
                return true;
            }
            ImportFiles(current ?? AddItem(), files);
            return true;
        }, Section == "Skills" ? null : text => CaptureText(text));
        saves.Tick += (_, _) => { saves.Stop(); Ui.Run(main, Commit); };
        layoutSaves.Tick += (_, _) => { layoutSaves.Stop(); Ui.Run(main, CommitLayout); };
        Window.LocationChanged += (_, _) => DelayLayout();
        Window.SizeChanged += (_, _) => DelayLayout();
        Window.Closing += (_, _) =>
        {
            saves.Stop();
            layoutSaves.Stop();
            Ui.Run(main, Commit);
            Ui.Run(main, CommitLayout);
        };
    }

    public void Show(Window launcher, int slot, CollectionWindow? peer, Card? selected)
    {
        Slot = slot;
        current = selected;
        var area = Ui.WorkArea(launcher);
        if (library.Settings.Windows.TryGetValue(LayoutKey, out var layout) && layout.Width >= Window.MinWidth && layout.Height >= Window.MinHeight)
        {
            Window.Width = Math.Min(area.Width, layout.Width);
            Window.Height = Math.Min(area.Height, layout.Height);
            Window.Left = layout.Left;
            Window.Top = layout.Top;
            windowColor = layout.Color;
            panel.Tint(windowColor);
            markWindowColor(windowColor);
            Ui.KeepOnScreen(Window, launcher);
        }
        else if (peer is not null && peer.Window.IsVisible)
        {
            Window.Left = peer.Window.Left + peer.Window.Width + 4;
            Window.Top = peer.Window.Top + (peer.Section == Section ? 28 : 0);
            if (Window.Left + Window.Width > area.Right) Window.Left = peer.Window.Left - Window.Width - 4;
            if (Window.Left < area.Left) Window.Left = peer.Window.Left + 30;
            Ui.KeepOnScreen(Window, launcher);
        }
        else panel.PlaceNear(launcher);

        Refresh();
        Window.Show();
        showing = true;
        DelayLayout();
    }

    private void DelayLayout()
    {
        if (!showing) return;
        layoutDirty = true;
        layoutSaves.Stop();
        layoutSaves.Start();
    }

    private void CommitLayout()
    {
        if (!layoutDirty) return;
        library.Settings.Windows[LayoutKey] = new()
        {
            Color = windowColor, Left = Window.Left, Top = Window.Top, Width = Window.ActualWidth, Height = Window.ActualHeight
        };
        library.SaveSettings();
        layoutDirty = false;
    }

    public void Refresh()
    {
        if (current is not null && !library.Items(Section).Contains(current)) current = null;
        bool editing = editor.IsKeyboardFocusWithin;
        string chosen = (categories.SelectedItem as ListBoxItem)?.Tag as string ?? "";
        refreshing = true;
        categories.Items.Clear();
        var cards = library.Items(Section);
        AddCategory("", Section == "Ideas" ? "All ideas" : "All categories", cards.Count, "#6750E8");
        int index = 0;
        foreach (var group in cards.Where(item => item.Category.Length > 0)
                     .GroupBy(item => item.Category, StringComparer.CurrentCultureIgnoreCase)
                     .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            string[] folderColors = ["#527C96", "#E69737", "#EC754D", "#3E4BCA"];
            AddCategory(group.Key, group.Key, group.Count(), folderColors[index++ % folderColors.Length]);
        }
        categories.SelectedItem = categories.Items.Cast<ListBoxItem>().FirstOrDefault(
            item => string.Equals((string)item.Tag, chosen, StringComparison.CurrentCultureIgnoreCase)) ?? categories.Items[0];

        void AddCategory(string value, string name, int count, string color)
        {
            var icon = GlassStyle.Icon("folder", 15, Ui.Brush(color));
            icon.Margin = new Thickness(0, 0, 6, 0);
            var description = Ui.Label(name, 12);
            description.TextWrapping = TextWrapping.NoWrap;
            description.TextTrimming = TextTrimming.CharacterEllipsis;
            var total = Ui.Label(count.ToString(), 11);
            total.Foreground = Ui.Muted;
            var row = new DockPanel { Children = { icon, total, description } };
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(total, Dock.Right);
            var tile = new ListBoxItem { Content = row, Tag = value, Padding = new Thickness(5, 3, 5, 3),
                HorizontalContentAlignment = HorizontalAlignment.Stretch };
            System.Windows.Automation.AutomationProperties.SetName(tile, name);
            categories.Items.Add(tile);
        }
        refreshing = false;
        FillList();
        if (!editing || current is null) Edit();
    }

    private void FillList()
    {
        if (refreshing) return;
        refreshing = true;
        list.Items.Clear();
        string query = search.Text.Trim();
        string category = (categories.SelectedItem as ListBoxItem)?.Tag as string ?? "";
        foreach (var card in library.Items(Section).AsEnumerable().Reverse())
        {
            if (category.Length > 0 && !string.Equals(card.Category, category, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (query.Length != 0 && !new[] { card.Name, card.Category, card.Text }.Any(x => x.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                && !card.Files.Any(x => x.Contains(query, StringComparison.CurrentCultureIgnoreCase))) continue;
            var label = Ui.Label(card.Name, 12, true);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            var picture = Section == "Ideas" ? AttachmentImage(card, 112) : null;
            UIElement content;
            Brush tileFill = Ui.Glass(card.Color);
            if (Section == "Skills")
            {
                var icon = Ui.Label(card.Icon.Length > 0 ? card.Icon : "✦", 24, true);
                icon.Foreground = Ui.Brush(card.Color.Length > 0 ? card.Color : "#7545EA");
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.Height = 29;
                content = icon;
                if (!Ui.Dark && card.Color.Length > 0)
                {
                    var tint = Ui.Brush(card.Color).Color;
                    tint.A = 43;
                    tileFill = new LinearGradientBrush(Colors.White, tint, 115);
                }
            }
            else if (Section == "Ideas")
            {
                var art = new Border { Height = 65, CornerRadius = new CornerRadius(7), Background = picture is null
                    ? Ui.Glass(card.Color) : new ImageBrush(picture) { Stretch = Stretch.UniformToFill }, Margin = new Thickness(0, 0, 0, 3) };
                if (picture is null) art.Child = GlassStyle.Icon("ideas", 25, Ui.Accent);
                content = Ui.Column(art, label);
            }
            else
            {
                var icon = GlassStyle.Icon(card.Files.Any(IsPicture) ? "image" : "prompt", 16, Ui.Accent);
                icon.Margin = new Thickness(1, 0, 6, 0);
                content = new DockPanel { Children = { icon, label } };
            }
            var tile = new Border { Child = content, Padding = new Thickness(5, 4, 5, 4), CornerRadius = new CornerRadius(8),
                Background = tileFill, BorderThickness = new Thickness(1),
                BorderBrush = Ui.Brush(Ui.Dark ? "#6B8476D7" : "#E8FFFFFF") };
            var item = new ListBoxItem { Content = tile, Tag = card, Padding = new Thickness(0), Margin = new Thickness(2),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = System.Windows.Input.Cursors.Hand };
            if (Section == "Skills") item.Width = 42;
            if (Section == "Ideas") item.Width = 76;
            item.ToolTip = card.Name;
            System.Windows.Automation.AutomationProperties.SetName(item, card.Name);
            list.Items.Add(item);
            if (card == current) list.SelectedItem = item;
            Ui.Draggable(item, () => Task.FromResult(Export(card)));
        }
        refreshing = false;
    }

    private void AddWindow()
    {
        Commit();
        var page = Section == "Ideas" ? AddItem(select: false) : null;
        owner.OpenCollection(Section, this, page);
    }

    private Card AddItem(string? name = null, bool select = true)
    {
        Commit();
        library.CheckSpace(Section, 512);
        var item = new Card { Name = name ?? $"New {Kind}", Icon = Section switch { "Ideas" => "✷", "Prompts" => "✎", _ => "✦" } };
        library.Add(Section, item);
        if (select) current = item;
        Refresh();
        if (select) Edit();
        owner.UpdateCollections(Section, this);
        return item;
    }

    private void Edit()
    {
        if (current is not { } item)
        {
            var icon = GlassStyle.Icon(Section == "Skills" ? "skills" : "plus", 30, Ui.Accent);
            var hint = Ui.Label(Section == "Skills" ? "Drop SKILL.md, a folder, or a ZIP here" : $"Add {Kind} or drop text and files", 12, true);
            hint.Margin = new Thickness(0, 7, 0, 0);
            hint.TextAlignment = TextAlignment.Center;
            var prompt = Ui.Column(icon, hint);
            prompt.VerticalAlignment = VerticalAlignment.Center;
            prompt.Margin = new Thickness(14);
            if (Section == "Skills") editor.Child = prompt;
            else
            {
                var add = Ui.Button("", () => AddItem(), $"Add {Kind}");
                add.Content = prompt;
                add.Margin = new Thickness(15);
                editor.Child = add;
            }
            return;
        }
        var form = Ui.Column();
        form.Margin = new Thickness(9, 4, 9, 8);
        var title = Ui.Text(item.Name, $"Rename the {Kind}");
        var category = Ui.Text(item.Category, "Enter a category");
        Persian(title);
        Persian(category);
        title.FontWeight = FontWeights.SemiBold;
        form.Children.Add(title);
        if (Section == "Skills")
        {
            form.Children.Add(Ui.Label("Category", 11, true));
            form.Children.Add(category);
        }
        if (Section != "Skills" && AttachmentImage(item, 480) is { } illustration)
        {
            var preview = new Border { Height = 96, CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 2, 0, 6),
                Background = new ImageBrush(illustration) { Stretch = Stretch.UniformToFill } };
            form.Children.Add(preview);
            var imageFile = item.Files.First(IsPicture);
            Ui.Draggable(preview, () => Task.FromResult(new[] { library.FilePath(Section, item, imageFile) }));
        }
        title.TextChanged += (_, _) => { item.Name = title.Text; Persian(title); Change(); };
        category.TextChanged += (_, _) => { item.Category = category.Text.Trim(); Persian(category); Change(); };
        if (Section == "Skills")
        {
            var icon = Ui.Choices(["✦", "✷", "★", "⚡", "◈", "●", "♛", "♥", "◉"], item.Icon);
            icon.SelectionChanged += (_, _) => { item.Icon = icon.SelectedItem as string ?? "✦"; Change(); };
            form.Children.Add(Ui.Row(Ui.Label("Icon"), icon));
        }
        else
        {
            var body = Ui.Text(item.Text, Section == "Prompts" ? "Write a prompt" : "Write an idea", multi: true);
            body.MinHeight = Section == "Ideas" ? 59 : 76;
            body.MaxHeight = 230;
            Persian(body);
            if (Section == "Prompts") form.Children.Add(Ui.Label("Prompt text", 11, true));
            form.Children.Add(body);
            body.TextChanged += (_, _) => { item.Text = body.Text; Persian(body); Change(); };
            var group = Ui.Row(GlassStyle.Icon("folder", 15, Ui.Accent), category);
            category.MinWidth = 92;
            group.Margin = new Thickness(1, 1, 0, 0);
            form.Children.Add(group);
        }

        form.Children.Add(Palette(item.Color, value => { item.Color = value; editor.Background = Ui.Glass(value); Change(); }, $"{Kind} color", out _));
        editor.Background = item.Color.Length == 0 ? Ui.Brush(Ui.Dark ? "#30395891" : "#8AFFFFFF") : Ui.Glass(item.Color);
        var handle = Ui.Frame(Ui.Label($"  ↗  Drag {Kind} out", 12, true), radius: 7);
        handle.Padding = new Thickness(3, 4, 3, 4);
        handle.Margin = new Thickness(0, 3, 0, 4);
        Ui.Draggable(handle, () => Task.FromResult(Export(item)));
        form.Children.Add(handle);

        var filesButton = Ui.Button(Section == "Skills" ? "Import files" : Section == "Prompts" ? "+ Reference" : "+ Attachment", () =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = $"Attach files to {item.Name}" };
            if (picker.ShowDialog(Window) != true) return;
            if (Section == "Skills") ImportSkills(picker.FileNames);
            else ImportFiles(item, picker.FileNames);
        });
        var delete = Ui.Button("Delete", () =>
        {
            if (owner.IsImporting) return;
            if (Ui.Message(Window, $"Delete {item.Name}?", buttons: MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Commit();
            library.Delete(Section, item);
            current = null;
            Refresh();
            owner.UpdateCollections(Section, this);
        });
        form.Children.Add(Ui.Row(filesButton, delete));
        foreach (string file in item.Files.ToArray()) AddAttachment(form, item, file);
        editor.Child = Ui.Scroll(form);
    }

    private void AddAttachment(StackPanel form, Card item, string file)
    {
        string path = library.FilePath(Section, item, file);
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var remove = Ui.Button("×", () =>
        {
            if (owner.IsImporting) return;
            int index = item.Files.IndexOf(file);
            item.Files.RemoveAt(index);
            try { library.Save(Section); }
            catch { item.Files.Insert(index, file); throw; }
            File.Delete(path);
            Edit();
            owner.UpdateCollections(Section, this);
        }, $"Remove {file}");
        DockPanel.SetDock(remove, Dock.Right);
        row.Children.Add(remove);
        var link = Ui.Button(file, () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }), $"Open {file}");
        Ui.Draggable(link, () => Task.FromResult(new[] { path }));
        row.Children.Add(link);
        form.Children.Add(row);

        if (IsPicture(file) && (Section == "Skills" || file != item.Files.First(IsPicture)))
        {
            try
            {
                var image = new Image { Source = Encoder.Bitmap(path, 240), Stretch = Stretch.Uniform, Height = 80 };
                form.Children.Add(image);
                Ui.Draggable(image, () => Task.FromResult(new[] { path }));
            }
            catch (Exception) { }
        }
    }

    private async void ImportSkills(string[] files)
    {
        if (owner.IsImporting) return;
        try
        {
            foreach (var file in files)
            {
                string name = Directory.Exists(file) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(file)) : Path.GetFileNameWithoutExtension(file);
                if (name.Equals("skill", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileName(Path.GetDirectoryName(file)) ?? name;
                var skill = AddItem(name);
                try { await owner.Attach(Section, skill, [file]); }
                catch { library.Delete(Section, skill); throw; }
            }
            status.Text = "Import saved";
        }
        catch (Exception e) { Ui.Error(Window, e); }
        finally { Refresh(); Edit(); owner.UpdateCollections(Section, this); }
    }

    private async void ImportFiles(Card item, string[] files)
    {
        status.Text = "Importing files…";
        try
        {
            await owner.Attach(Section, item, files);
            status.Text = "Attachments saved";
        }
        catch (Exception error) { Ui.Error(Window, error); }
        finally { Refresh(); Edit(); owner.UpdateCollections(Section, this); }
    }

    private void CaptureText(string value)
    {
        var item = current ?? AddItem();
        item.Text += (item.Text.Length > 0 ? Environment.NewLine : "") + value;
        Change();
        Edit();
    }

    private string[] Export(Card item)
    {
        Commit();
        var paths = item.Files.Select(file => library.FilePath(Section, item, file)).Where(File.Exists).ToList();
        if (Section != "Skills")
        {
            var folder = Path.Combine(library.ExportFolder(), item.Id);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Library.SafeName(item.Name) + ".txt");
            File.WriteAllText(path, item.Text);
            paths.Insert(0, path);
        }
        return paths.ToArray();
    }

    private void Change()
    {
        dirty = true;
        saves.Stop();
        saves.Start();
    }

    private void Commit()
    {
        if (!dirty) return;
        library.Save(Section);
        dirty = false;
        status.Text = "Saved";
        bool editing = editor.IsKeyboardFocusWithin;
        if (editing) FillList();
        else Refresh();
        owner.UpdateCollections(Section, this);
    }

    private ImageSource? AttachmentImage(Card item, int width)
    {
        if (item.Files.FirstOrDefault(IsPicture) is not { } file) return null;
        try { return Encoder.Bitmap(library.FilePath(Section, item, file), width); }
        catch (IOException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (FileFormatException) { return null; }
    }

    private static bool IsPicture(string file) => Path.GetExtension(file).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tiff";

    private static Style MenuItemStyle()
    {
        var shell = new FrameworkElementFactory(typeof(Border), "Shell");
        shell.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        shell.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        shell.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        shell.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        shell.AppendChild(content);
        var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = shell };
        var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(Border.BorderBrushProperty, Ui.Accent, "Shell"));
        selected.Setters.Add(new Setter(Border.BackgroundProperty, Ui.Brush(Ui.Dark ? "#714F9CB8" : "#B5CDB9FF"), "Shell"));
        template.Triggers.Add(selected);
        var over = new Trigger { Property = ListBoxItem.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BorderBrushProperty, Ui.Brush(Ui.Dark ? "#B99AFE" : "#A891ED"), "Shell"));
        template.Triggers.Add(over);
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    private static StackPanel Palette(string current, Action<string> changed, string title, out Action<string> mark)
    {
        var row = Ui.Row();
        var swatches = new Dictionary<string, (Border Ring, Button Button)>();
        void Mark(string selected)
        {
            foreach (var (color, (ring, button)) in swatches)
            {
                ring.BorderBrush = color == selected ? Ui.Accent : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, color == selected ? "Selected" : "");
            }
        }
        foreach (string color in Ui.Colors)
        {
            var swatch = Ui.Button("", () => { changed(color); Mark(color); },
                color.Length == 0 ? $"Default {title.ToLowerInvariant()}" : $"{title} {color}");
            var dot = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1),
                Background = Ui.Brush(color.Length == 0 ? "#ECECFF" : color), BorderBrush = Ui.Brush("#B4FFFFFF") };
            var ring = new Border { Width = 19, Height = 19, CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1.5), Child = dot };
            swatches.Add(color, (ring, swatch));
            swatch.Content = ring;
            swatch.Padding = new Thickness(0);
            swatch.MinHeight = 0;
            swatch.Height = 22;
            swatch.Width = 22;
            swatch.BorderThickness = new Thickness(0);
            swatch.Background = Brushes.Transparent;
            swatch.Margin = new Thickness(1);
            row.Children.Add(swatch);
        }
        row.Margin = new Thickness(4, 0, 0, 0);
        Mark(current);
        mark = Mark;
        return row;
    }

    private static void Persian(TextBox input)
    {
        char first = input.Text.FirstOrDefault(char.IsLetter);
        input.FlowDirection = first is >= '\u0600' and <= '\u08FF' ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }
}
