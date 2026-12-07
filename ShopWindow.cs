using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shop;

internal sealed partial class ShopWindow : Window
{
    private readonly Store store;
    private readonly CultureInfo culture = CultureInfo.GetCultureInfo("ru-RU");
    private int role;
    private string fullName = "";
    private bool CanBrowseOrders => role is 1 or 2;
    private bool CanEdit => role == 1;

    internal ShopWindow(Store store)
    {
        this.store = store;
        Width = 1080;
        Height = 720;
        MinWidth = 680;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.White;
        FontFamily = new FontFamily(Setup.Font);
        Language = System.Windows.Markup.XmlLanguage.GetLanguage("ru-RU");
        Icon = LoadImage("icon.png");
        ShowLogin();
    }

    private static Brush Color(string hex) =>
        (Brush)new BrushConverter().ConvertFromString(hex)!;

    private static TextBlock Text(string text, double size = 14) => new()
    {
        Text = text,
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 3, 0, 3)
    };

    private static Button Button(string label, Action click, bool primary = false)
    {
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 3, 8, 3),
            Background = primary ? Color(Setup.Accent) : Brushes.White,
            Foreground = primary && Setup.DarkAccent ? Brushes.White : Brushes.Black
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static ComboBox Choices(System.Collections.IEnumerable source) => new()
    {
        ItemsSource = source,
        SelectedIndex = 0,
        MinWidth = 145,
        Margin = new Thickness(0, 3, 8, 3)
    };

    private static ImageSource? LoadImage(string name)
    {
        try
        {
            if (Path.GetFileName(name) != name)
                return null;
            using var stream = File.OpenRead(Path.Combine(Store.ImageDirectory, name));
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            NotSupportedException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static Image Picture(string? name, double width, double height) => new()
    {
        Source = LoadImage(name ?? "picture.png") ?? LoadImage("picture.png"),
        Stretch = Stretch.Uniform,
        Width = width,
        Height = height,
        Margin = new Thickness(0, 0, 14, 0)
    };

    private DockPanel Page(string title)
    {
        Title = Setup.Name + " — " + title;
        var page = new DockPanel { Margin = new Thickness(18) };
        var header = new DockPanel { Background = Color(Setup.Secondary), Margin = new Thickness(0, 0, 0, 10) };
        var user = Text(fullName);
        user.Margin = new Thickness(8, 12, 12, 8);
        DockPanel.SetDock(user, Dock.Right);
        header.Children.Add(user);
        var heading = Text(title, 24);
        heading.Margin = new Thickness(12, 8, 12, 8);
        header.Children.Add(heading);
        DockPanel.SetDock(header, Dock.Top);
        page.Children.Add(header);
        Content = page;
        return page;
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or IOException or
            UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            string message = ex is Microsoft.Data.SqlClient.SqlException sql
                ? sql.Number switch
                {
                    2601 or 2627 => "Такое значение уже есть в базе. Проверьте уникальность артикула.",
                    547 => "Запись связана с другими данными. Обновите список и проверьте связи.",
                    _ => "Операция с базой не выполнена. " + sql.Message
                }
                : ex.Message;
            Notice(message, MessageBoxImage.Error);
        }
    }

    private void Notice(string message, MessageBoxImage icon = MessageBoxImage.Warning) =>
        MessageBox.Show(this, message, icon == MessageBoxImage.Error ? "Ошибка" : "Проверьте данные",
            MessageBoxButton.OK, icon);

    private static bool Confirm(Window owner, string message) => MessageBox.Show(owner, message, "Подтверждение удаления",
        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void ShowLogin()
    {
        role = 0;
        fullName = "";
        var page = Page("Вход в систему");
        var form = new StackPanel
        {
            Width = 320,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        page.Children.Add(form);
        form.Children.Add(Picture("icon.png", 110, 110));
        form.Children.Add(Text(Setup.Name, 23));
        var login = new TextBox { Padding = new Thickness(5) };
        var password = new PasswordBox { Padding = new Thickness(5) };
        form.Children.Add(Text("Логин"));
        form.Children.Add(login);
        form.Children.Add(Text("Пароль"));
        form.Children.Add(password);
        var signIn = Button("Войти", () => Try(() =>
        {
            var user = store.Login(login.Text, password.Password);
            if (user is null)
            {
                Notice("Логин или пароль введён неверно. Проверьте раскладку и повторите вход.");
                return;
            }
            (role, fullName) = user.Value;
            ShowCatalog();
        }), true);
        signIn.IsDefault = true;
        form.Children.Add(signIn);
        form.Children.Add(Button("Войти как гость", () => Try(() =>
        {
            fullName = "Гость";
            ShowCatalog();
        })));
    }

    private static string Value(DataRow row, string column) => Convert.ToString(row[column]) ?? "";
    private static long Number(DataRow row, string column) => Convert.ToInt64(row[column]);

    private void ShowCatalog()
    {
        var products = store.Read(Store.ProductQuery + " ORDER BY p.Id").Rows.Cast<DataRow>().ToArray();
        var page = Page("Каталог товаров");
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(bar, Dock.Top);
        page.Children.Add(bar);
        bar.Children.Add(Button("Выйти", ShowLogin));
        if (CanBrowseOrders)
            AddOrdersButton(bar);
        if (CanEdit)
            AddProductButton(bar);

        var search = new TextBox
        {
            Width = 210,
            Margin = new Thickness(0, 3, 8, 3),
            ToolTip = "Поиск по артикулу, названию, описанию и справочникам"
        };
        var labels = new List<string> { "Без сортировки", "Остаток ↑", "Остаток ↓", "Цена ↑", "Цена ↓" };
        if (Setup.DiscountSort)
            labels.AddRange(["Скидка ↑", "Скидка ↓"]);
        var sort = Choices(labels);
        var filterValues = Setup.FilterColumn == ""
            ? new[] { "Все диапазоны", "0–11,99 %", "12–18,99 %", "19 % и более" }
            : new[] { Setup.AllFilters }.Concat(products.Select(row => Value(row, Setup.FilterColumn))
                .Distinct().OrderBy(value => value)).ToArray();
        var filter = Choices(filterValues);
        if (CanBrowseOrders)
        {
            bar.Children.Add(Text("Поиск "));
            bar.Children.Add(search);
            bar.Children.Add(sort);
            bar.Children.Add(filter);
        }
        var cards = new StackPanel();
        page.Children.Add(new ScrollViewer { Content = cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        void Refresh()
        {
            var terms = search.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var results = products.Where(row =>
            {
                string searchable = string.Join(" ", new[] { "Article", "Name", "Description",
                    "Category", "Manufacturer", "Supplier", "Unit" }.Select(column => Value(row, column)));
                return terms.All(term => searchable.Contains(term, StringComparison.CurrentCultureIgnoreCase))
                    && MatchesFilter(row, filter.SelectedIndex, filter.SelectedItem as string);
            });
            results = sort.SelectedIndex switch
            {
                1 => results.OrderBy(row => Number(row, "Stock")),
                2 => results.OrderByDescending(row => Number(row, "Stock")),
                3 => results.OrderBy(row => Number(row, "PriceCents")),
                4 => results.OrderByDescending(row => Number(row, "PriceCents")),
                5 => results.OrderBy(row => Number(row, "DiscountPoints")),
                6 => results.OrderByDescending(row => Number(row, "DiscountPoints")),
                _ => results
            };
            cards.Children.Clear();
            foreach (var row in results)
                cards.Children.Add(ProductCard(row));
            if (cards.Children.Count == 0)
                cards.Children.Add(Text("Товары не найдены."));
        }

        search.TextChanged += (_, _) => Refresh();
        sort.SelectionChanged += (_, _) => Refresh();
        filter.SelectionChanged += (_, _) => Refresh();
        Refresh();
    }

    private static bool MatchesFilter(DataRow row, int index, string? selected)
    {
        if (index <= 0)
            return true;
        if (Setup.FilterColumn != "")
            return Value(row, Setup.FilterColumn) == selected;
        long discount = Number(row, "DiscountPoints");
        return index switch { 1 => discount < 1200, 2 => discount >= 1200 && discount < 1900, _ => discount >= 1900 };
    }

    private FrameworkElement ProductCard(DataRow row)
    {
        long discount = Number(row, "DiscountPoints");
        long stock = Number(row, "Stock");
        decimal price = Number(row, "PriceCents") / 100m;
        bool highlighted = stock > 0 && discount > Setup.DiscountThreshold * 100;
        var card = new DockPanel
        {
            Background = stock == 0 ? Color(Setup.OutOfStock) :
                highlighted ? Color(Setup.DiscountColor) : Color("#F7F7FA"),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var photo = Picture(row["Photo"] as string, 136, 94);
        card.Children.Add(photo);
        var detail = new StackPanel { Margin = new Thickness(6) };
        if (highlighted && Setup.DarkDiscount)
            detail.SetValue(TextElementForeground, Brushes.White);
        card.Children.Add(detail);
        detail.Children.Add(Text(Value(row, "Category") + " | " + Value(row, "Name"), 18));
        detail.Children.Add(Text("Артикул: " + Value(row, "Article") + "\n" + Value(row, "Description")));
        detail.Children.Add(Text("Производитель: " + Value(row, "Manufacturer") + "   Поставщик: " + Value(row, "Supplier")));
        detail.Children.Add(Text($"Остаток: {stock} {Value(row, "Unit")}   Скидка: {discount / 100m:0.##}%"));
        var prices = new WrapPanel { Background = Brushes.White };
        if (discount > 0)
        {
            var old = Text(price.ToString("C", culture) + "   ");
            old.Foreground = Brushes.Red;
            old.TextDecorations = TextDecorations.Strikethrough;
            prices.Children.Add(old);
        }
        var final = Text((price * (1 - discount / 10000m)).ToString("C", culture));
        final.Foreground = Brushes.Black;
        prices.Children.Add(final);
        detail.Children.Add(prices);
        if (CanEdit)
        {
            card.Cursor = System.Windows.Input.Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) => Try(() => EditProduct(row));
        }
        return card;
    }

    private static readonly DependencyProperty TextElementForeground =
        System.Windows.Documents.TextElement.ForegroundProperty;

    partial void AddProductButton(Panel panel);
    partial void EditProduct(DataRow? selected);
    partial void AddOrdersButton(Panel panel);
}