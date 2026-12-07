using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Shop;

internal sealed partial class ShopWindow
{
    private Window Editor(string title, StackPanel form) => new()
    {
        Owner = this,
        Title = title,
        Width = 560,
        Height = 670,
        Icon = Icon,
        FontFamily = FontFamily,
        Language = Language,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Content = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
    };

    private static TextBox Field(Panel form, string label, string value = "", bool readOnly = false)
    {
        var box = new TextBox { Text = value, IsReadOnly = readOnly, Padding = new Thickness(4) };
        form.Children.Add(Text(label));
        form.Children.Add(box);
        return box;
    }

    private static ComboBox Select(Panel form, string label, DataView source, object? selected,
        string display = "Name")
    {
        var box = Choices(source);
        box.DisplayMemberPath = display;
        box.SelectedValuePath = "Id";
        box.SelectedIndex = 0;
        if (selected is not null)
            box.SelectedValue = selected;
        form.Children.Add(Text(label));
        form.Children.Add(box);
        return box;
    }

    private ComboBox Lookup(Panel form, string label, string table, DataRow? row, string column,
        string display = "Name") =>
        Select(form, label, store.Read($"SELECT * FROM dbo.{table} ORDER BY {display}").DefaultView,
            row?[column], display);

    private static string FieldValue(DataRow? row, string column) => row is null ? "" : Value(row, column);

    private static void EditorMessage(Window editor, string message) =>
        MessageBox.Show(editor, message, "Проверьте данные", MessageBoxButton.OK, MessageBoxImage.Warning);

    partial void AddProductButton(Panel panel) =>
        panel.Children.Add(Button("Добавить товар", () => Try(() => EditProduct(null)), true));

    partial void EditProduct(DataRow? selected)
    {
        if (!CanEdit)
            return;
        long? id = selected is null ? null : Number(selected, "Id");
        var row = id is null ? null : store.Read(Store.ProductQuery + " WHERE p.Id=@id", ("@id", id)).Rows[0];
        var form = new StackPanel { Margin = new Thickness(16) };
        var editor = Editor(id is null ? "Добавление товара" : "Редактирование товара", form);
        if (id is not null)
            Field(form, "ID", id.ToString()!, true);
        string? oldPhoto = row?["Photo"] as string;
        var preview = Picture(oldPhoto, 150, 100);
        form.Children.Add(preview);
        BitmapSource? newImage = null;
        form.Children.Add(Button("Выбрать фото", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp" };
            if (dialog.ShowDialog(editor) != true)
                return;
            try
            {
                using var input = File.OpenRead(dialog.FileName);
                var frame = BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                double scale = Math.Min(1, Math.Min(300.0 / frame.PixelWidth, 200.0 / frame.PixelHeight));
                newImage = scale < 1 ? new TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(scale, scale)) : frame;
                preview.Source = newImage;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or FormatException or UnauthorizedAccessException)
            {
                EditorMessage(editor, "Не удалось открыть фото. Выберите исправный файл PNG или JPEG.");
            }
        }));
        var article = Field(form, "Артикул", FieldValue(row, "Article"));
        var name = Field(form, "Наименование", FieldValue(row, "Name"));
        var category = Lookup(form, "Категория", "Categories", row, "CategoryId");
        var description = Field(form, "Описание", FieldValue(row, "Description"));
        description.TextWrapping = TextWrapping.Wrap;
        var maker = Lookup(form, "Производитель", "Manufacturers", row, "ManufacturerId");
        var supplier = Lookup(form, "Поставщик", "Suppliers", row, "SupplierId");
        var unit = Lookup(form, "Единица измерения", "Units", row, "UnitId");
        var price = Field(form, "Цена, руб.", row is null ? "0" : (Number(row, "PriceCents") / 100m).ToString(culture));
        var stock = Field(form, "Количество на складе", row is null ? "0" : FieldValue(row, "Stock"));
        var discount = Field(form, "Скидка, %", row is null ? "0" : (Number(row, "DiscountPoints") / 100m).ToString(culture));

        form.Children.Add(Button("Сохранить", () => Try(() =>
        {
            if (string.IsNullOrWhiteSpace(article.Text) || article.Text.Contains(',') || string.IsNullOrWhiteSpace(name.Text))
            {
                EditorMessage(editor, "Заполните артикул и наименование. Артикул должен быть без запятых.");
                return;
            }
            var styles = System.Globalization.NumberStyles.AllowDecimalPoint;
            if (!decimal.TryParse(price.Text.Trim().Replace('.', ','), styles, culture, out decimal amount) ||
                amount > long.MaxValue / 100m || decimal.Round(amount, 2) != amount ||
                !int.TryParse(stock.Text, out int quantity) || quantity < 0 ||
                !decimal.TryParse(discount.Text.Trim().Replace('.', ','), styles, culture, out decimal percent) ||
                percent > 100 || decimal.Round(percent, 2) != percent)
            {
                EditorMessage(editor, "Введите неотрицательную цену с точностью до копеек, целый остаток и скидку от 0 до 100 % с двумя знаками после запятой.");
                return;
            }

            string? added = null;
            try
            {
                if (newImage is not null)
                {
                    Directory.CreateDirectory(Store.ImageDirectory);
                    added = "photo-" + Guid.NewGuid().ToString("N") + ".png";
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(newImage));
                    using var output = File.Create(Path.Combine(Store.ImageDirectory, added));
                    encoder.Save(output);
                }
                const string columns = "Article,Name,CategoryId,SupplierId,ManufacturerId,UnitId,PriceCents,Stock,DiscountPoints,Description,Photo";
                const string values = "@article,@name,@category,@supplier,@maker,@unit,@price,@stock,@discount,@description,@photo";
                string sql = id is null ? $"INSERT INTO dbo.Products({columns}) VALUES({values})" :
                    $"UPDATE dbo.Products SET Article=@article, Name=@name, CategoryId=@category, " +
                    "SupplierId=@supplier, ManufacturerId=@maker, UnitId=@unit, PriceCents=@price, " +
                    "Stock=@stock, DiscountPoints=@discount, Description=@description, Photo=@photo WHERE Id=@id";
                var parameters = new List<(string, object?)>
                {
                    ("@article", article.Text.Trim()), ("@name", name.Text.Trim()), ("@category", category.SelectedValue),
                    ("@supplier", supplier.SelectedValue), ("@maker", maker.SelectedValue), ("@unit", unit.SelectedValue),
                    ("@price", (long)(amount * 100)), ("@stock", quantity), ("@discount", (long)(percent * 100)),
                    ("@description", description.Text.Trim()), ("@photo", added ?? oldPhoto)
                };
                if (id is not null)
                    parameters.Add(("@id", id));
                store.Write(sql, parameters.ToArray());
            }
            catch
            {
                if (added is not null)
                    RemoveUnusedPhoto(added);
                throw;
            }

            editor.DialogResult = true;
            if (added is not null)
                RemoveUnusedPhoto(oldPhoto);
        }), true));

        if (id is not null)
        {
            form.Children.Add(Button("Удалить товар", () => Try(() =>
            {
                if (store.Read("SELECT TOP (1) 1 FROM dbo.OrderItems WHERE ProductId=@id", ("@id", id)).Rows.Count > 0)
                {
                    EditorMessage(editor, "Этот товар входит в заказ. Удаление недоступно.");
                    return;
                }
                if (!Confirm(editor, "Удалить выбранный товар?"))
                    return;
                store.Write("DELETE FROM dbo.Products WHERE Id=@id", ("@id", id));
                editor.DialogResult = true;
                RemoveUnusedPhoto(oldPhoto);
            })));
        }
        form.Children.Add(Button("Назад", editor.Close));
        if (editor.ShowDialog() == true)
            ShowCatalog();
    }

    private void RemoveUnusedPhoto(string? filename)
    {
        if (filename is null || filename == "picture.png" || Path.GetFileName(filename) != filename)
            return;
        if (store.Read("SELECT TOP (1) 1 FROM dbo.Products WHERE Photo=@photo", ("@photo", filename)).Rows.Count == 0)
            File.Delete(Path.Combine(Store.ImageDirectory, filename));
    }
}