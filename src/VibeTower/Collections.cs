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
    private readonly ComboBox categories;
    private readonly ListBox list;
    private readonly Grid main;
    private readonly Border editor;
    private readonly TextBlock status;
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
        var title = section switch { "Skills" => "Manage Skill", "Prompts" => "Manage Prompt", _ => "Ideas" };
        panel = new PanelWindow(title, 475, 438, AddWindow);
        status = Ui.Label("", 11);
        status.Margin = new Thickness(5, 0, 0, 0);
        var palette = Palette(windowColor, color => { windowColor = color; panel.Tint(color); DelayLayout(); }, "Window color");
        var footer = Ui.Row(Ui.Label("Background", 11, true), palette);
        footer.Margin = new Thickness(10, 1, 8, 9);
        DockPanel.SetDock(footer, Dock.Bottom);
        DockPanel.SetDock(status, Dock.Bottom);
        panel.Contents.Children.Add(footer);
        panel.Contents.Children.Add(status);

        search = Ui.Text(hint: $"Search {section.ToLowerInvariant()}");
        var toolbar = new DockPanel { Margin = new Thickness(9, 0, 9, 3) };
        var add = Ui.Button($"+  Add {Kind}", () => AddItem(), primary: true);
        DockPanel.SetDock(add, Dock.Right);
        toolbar.Children.Add(add);
        toolbar.Children.Add(Ui.Search(search, $"Search {Section.ToLowerInvariant()}"));
        DockPanel.SetDock(toolbar, Dock.Top);
        panel.Contents.Children.Add(toolbar);
        main = new Grid { Margin = new Thickness(9, 0, 9, 2) };
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 100 });
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var sidebar = new DockPanel { Margin = new Thickness(0, 0, 5, 0) };
        categories = Ui.Choices(["All categories"], "All categories");
        categories.ToolTip = "Filter by category";
        DockPanel.SetDock(categories, Dock.Top);
        sidebar.Children.Add(categories);
        list = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ui.Ink,
            HorizontalContentAlignment = HorizontalAlignment.Stretch };
        System.Windows.Automation.AutomationProperties.SetName(list, section);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list, true);
        sidebar.Children.Add(list);
        main.Children.Add(sidebar);
        editor = new Border { CornerRadius = new CornerRadius(9), Background = Ui.Glass(),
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
        string chosen = categories.SelectedItem as string ?? "All categories";
        refreshing = true;
        categories.Items.Clear();
        categories.Items.Add("All categories");
        foreach (string category in library.Items(Section).Select(item => item.Category).Where(x => x.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
            categories.Items.Add(category);
        categories.SelectedItem = categories.Items.Contains(chosen) ? chosen : "All categories";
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
        string category = categories.SelectedItem as string ?? "All categories";
        foreach (var card in library.Items(Section).AsEnumerable().Reverse())
        {
            if (category != "All categories" && !string.Equals(card.Category, category, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (query.Length != 0 && !new[] { card.Name, card.Category, card.Text }.Any(x => x.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                && !card.Files.Any(x => x.Contains(query, StringComparison.CurrentCultureIgnoreCase))) continue;
            var label = Ui.Label($"{card.Icon}  {card.Name}", bold: true);
            var headline = Ui.Column(label, Ui.Label(card.Category.Length > 0 ? card.Category : "Uncategorized", 10));
            var tile = Ui.Frame(headline, card.Color, 8);
            tile.Padding = new Thickness(6, 4, 5, 4);
            var item = new ListBoxItem { Content = tile, Tag = card, Padding = new Thickness(0), Margin = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch };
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
            editor.Child = new TextBlock { Text = Section == "Skills" ? "Drop SKILL.md, a folder, or a ZIP here." : $"Select or add a {Kind}. Drop text and files here.", Foreground = Ui.Muted,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(11), VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
            return;
        }
        var form = Ui.Column();
        form.Margin = new Thickness(8, 0, 8, 8);
        var title = Ui.Text(item.Name, $"Rename the {Kind}");
        var category = Ui.Text(item.Category, "Enter a category");
        Persian(title);
        Persian(category);
        form.Children.Add(Ui.Label("Name", 11, true));
        form.Children.Add(title);
        form.Children.Add(Ui.Label("Category", 11, true));
        form.Children.Add(category);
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
            body.MinHeight = 79;
            body.MaxHeight = 230;
            Persian(body);
            form.Children.Add(Ui.Label(Section == "Prompts" ? "Prompt text" : "Idea text", 11, true));
            form.Children.Add(body);
            body.TextChanged += (_, _) => { item.Text = body.Text; Persian(body); Change(); };
        }

        form.Children.Add(Palette(item.Color, value => { item.Color = value; editor.Background = Ui.Glass(value); Change(); }, $"{Kind} color"));
        editor.Background = Ui.Glass(item.Color);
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

        if (new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tiff" }.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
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

    private static StackPanel Palette(string current, Action<string> changed, string title)
    {
        var row = Ui.Row();
        foreach (string color in Ui.Colors)
        {
            var swatch = Ui.Button("●", () => changed(color), string.IsNullOrEmpty(color) ? $"Default {title.ToLowerInvariant()}" : $"{title} {color}");
            swatch.Content = new TextBlock { Text = "●", Foreground = color.Length == 0 ? Ui.Muted : Ui.Brush(color), FontSize = 11 };
            swatch.Padding = new Thickness(1);
            swatch.MinHeight = 18;
            swatch.Width = 20;
            row.Children.Add(swatch);
        }
        return row;
    }

    private static void Persian(TextBox input)
    {
        char first = input.Text.FirstOrDefault(char.IsLetter);
        input.FlowDirection = first is >= '\u0600' and <= '\u08FF' ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }
}
