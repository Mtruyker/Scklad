using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Data.SqlClient;

namespace Scklad;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<InvoiceLine> _receiptLines = [];
    private readonly ObservableCollection<InvoiceLine> _saleLines = [];
    private DataTable _products = new();
    private DataTable _suppliers = new();
    private DataTable _clients = new();
    private string _lastReportTitle = "Отчёт";

    public MainWindow()
    {
        InitializeComponent();

        ReceiptDatePicker.SelectedDate = DateTime.Today;
        SaleDatePicker.SelectedDate = DateTime.Today;
        PaymentDatePicker.SelectedDate = DateTime.Today;
        ReportFromPicker.SelectedDate = DateTime.Today.AddMonths(-1);
        ReportToPicker.SelectedDate = DateTime.Today;
        ReceiptNumberBox.Text = $"П-{DateTime.Now:yyyyMMdd-HHmm}";
        SaleNumberBox.Text = $"Р-{DateTime.Now:yyyyMMdd-HHmm}";
        ReceiptLinesGrid.ItemsSource = _receiptLines;
        SaleLinesGrid.ItemsSource = _saleLines;

        try
        {
            Database.EnsureCreated();
            RefreshAll();
            SetStatus("База данных готова");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Не удалось подключиться к SQL Server.\n\nПроверьте строку подключения в Database.cs и наличие SQL Server.\n\n{ex.Message}",
                "Ошибка подключения", MessageBoxButton.OK, MessageBoxImage.Error);
            SetStatus("Нет подключения к SQL Server");
        }
    }

    private void RefreshAll_Click(object sender, RoutedEventArgs e) => RefreshAll();

    private void RefreshAll()
    {
        LoadCatalogs();
        LoadDocuments();
        LoadPayments();
        UpdateReceiptTotal();
        UpdateSaleTotal();
    }

    private void LoadCatalogs()
    {
        _products = Database.Query("""
            SELECT ID, Наименование, Артикул, ЕдИзм, ЦенаЗакупки, ЦенаПродажи, ТекущееКоличество
            FROM dbo.Товары WHERE ПометкаУдаления = 0 ORDER BY Наименование
            """);
        _suppliers = Database.Query("""
            SELECT ID, Наименование, ИНН, Контакт, Телефон, Адрес
            FROM dbo.Поставщики WHERE ПометкаУдаления = 0 ORDER BY Наименование
            """);
        _clients = Database.Query("""
            SELECT ID, Наименование, ИНН, Контакт, Телефон, Адрес
            FROM dbo.Клиенты WHERE ПометкаУдаления = 0 ORDER BY Наименование
            """);

        ProductsGrid.ItemsSource = _products.DefaultView;
        SuppliersGrid.ItemsSource = _suppliers.DefaultView;
        ClientsGrid.ItemsSource = _clients.DefaultView;

        SetCombo(ReceiptProductCombo, _products);
        SetCombo(SaleProductCombo, _products);
        SetCombo(ReceiptSupplierCombo, _suppliers);
        SetCombo(PaymentSupplierCombo, _suppliers);
        SetCombo(ReportSupplierCombo, _suppliers);
        SetCombo(SaleClientCombo, _clients);
        SetCombo(PaymentClientCombo, _clients);
        SetCombo(ReportClientCombo, _clients);
    }

    private static void SetCombo(ComboBox combo, DataTable table)
    {
        combo.ItemsSource = table.DefaultView;
        if (combo.Items.Count > 0 && combo.SelectedIndex < 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    private void LoadDocuments()
    {
        ReceiptsGrid.ItemsSource = Database.Query("""
            SELECT n.ID, n.Номер, n.Дата, p.Наименование AS Поставщик,
                   SUM(s.Количество * s.ЦенаЗакупки) AS Сумма
            FROM dbo.ПриходныеНакладные n
            JOIN dbo.Поставщики p ON p.ID = n.ПоставщикID
            JOIN dbo.СтрокиПрихода s ON s.НакладнаяID = n.ID
            GROUP BY n.ID, n.Номер, n.Дата, p.Наименование
            ORDER BY n.Дата DESC, n.ID DESC
            """).DefaultView;

        SalesGrid.ItemsSource = Database.Query("""
            SELECT n.ID, n.Номер, n.Дата, c.Наименование AS Клиент,
                   SUM(s.Количество * s.ЦенаПродажи) AS Сумма
            FROM dbo.РасходныеНакладные n
            JOIN dbo.Клиенты c ON c.ID = n.КлиентID
            JOIN dbo.СтрокиРасхода s ON s.НакладнаяID = n.ID
            GROUP BY n.ID, n.Номер, n.Дата, c.Наименование
            ORDER BY n.Дата DESC, n.ID DESC
            """).DefaultView;
    }

    private void LoadPayments()
    {
        SupplierPaymentsGrid.ItemsSource = Database.Query("""
            SELECT pay.ID, pay.Дата, s.Наименование AS Поставщик, pay.Сумма
            FROM dbo.ПлатежиПоставщикам pay
            JOIN dbo.Поставщики s ON s.ID = pay.ПоставщикID
            ORDER BY pay.Дата DESC, pay.ID DESC
            """).DefaultView;

        ClientPaymentsGrid.ItemsSource = Database.Query("""
            SELECT pay.ID, pay.Дата, c.Наименование AS Клиент, pay.Сумма
            FROM dbo.ПлатежиКлиентов pay
            JOIN dbo.Клиенты c ON c.ID = pay.КлиентID
            ORDER BY pay.Дата DESC, pay.ID DESC
            """).DefaultView;
    }

    private void AddProduct_Click(object sender, RoutedEventArgs e)
    {
        if (!ReadProductForm(out var name, out var article, out var unit, out var purchase, out var sale, out var quantity)) return;
        Database.ExecuteNonQuery("""
            INSERT INTO dbo.Товары (Наименование, Артикул, ЕдИзм, ЦенаЗакупки, ЦенаПродажи, ТекущееКоличество)
            VALUES (@name, @article, @unit, @purchase, @sale, @quantity)
            """, P("@name", name), P("@article", article), P("@unit", unit), P("@purchase", purchase), P("@sale", sale), P("@quantity", quantity));
        RefreshAll();
        SetStatus("Товар добавлен");
    }

    private void UpdateProduct_Click(object sender, RoutedEventArgs e)
    {
        if (!SelectedId(ProductsGrid, out var id) || !ReadProductForm(out var name, out var article, out var unit, out var purchase, out var sale, out var quantity)) return;
        Database.ExecuteNonQuery("""
            UPDATE dbo.Товары
            SET Наименование=@name, Артикул=@article, ЕдИзм=@unit, ЦенаЗакупки=@purchase,
                ЦенаПродажи=@sale, ТекущееКоличество=@quantity
            WHERE ID=@id
            """, P("@id", id), P("@name", name), P("@article", article), P("@unit", unit), P("@purchase", purchase), P("@sale", sale), P("@quantity", quantity));
        RefreshAll();
        SetStatus("Товар изменён");
    }

    private void DeleteProduct_Click(object sender, RoutedEventArgs e) => MarkDeleted(ProductsGrid, "dbo.Товары", "Товар помечен на удаление");

    private bool ReadProductForm(out string name, out string article, out string unit, out decimal purchase, out decimal sale, out decimal quantity)
    {
        name = ProductNameBox.Text.Trim();
        article = ProductArticleBox.Text.Trim();
        unit = string.IsNullOrWhiteSpace(ProductUnitBox.Text) ? "шт" : ProductUnitBox.Text.Trim();
        purchase = sale = quantity = 0;
        if (name.Length == 0) return Warn("Укажите наименование товара");
        return ReadDecimal(ProductPurchasePriceBox, "цена закупки", out purchase, true)
               && ReadDecimal(ProductSalePriceBox, "цена продажи", out sale, true)
               && ReadDecimal(ProductQuantityBox, "текущее количество", out quantity, true);
    }

    private void ProductsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProductsGrid.SelectedItem is not DataRowView row) return;
        ProductNameBox.Text = S(row, "Наименование");
        ProductArticleBox.Text = S(row, "Артикул");
        ProductUnitBox.Text = S(row, "ЕдИзм");
        ProductPurchasePriceBox.Text = S(row, "ЦенаЗакупки");
        ProductSalePriceBox.Text = S(row, "ЦенаПродажи");
        ProductQuantityBox.Text = S(row, "ТекущееКоличество");
    }

    private void AddSupplier_Click(object sender, RoutedEventArgs e) => AddCounterparty("dbo.Поставщики", SupplierNameBox, SupplierInnBox, SupplierContactBox, SupplierPhoneBox, SupplierAddressBox, "Поставщик добавлен");
    private void UpdateSupplier_Click(object sender, RoutedEventArgs e) => UpdateCounterparty(SuppliersGrid, "dbo.Поставщики", SupplierNameBox, SupplierInnBox, SupplierContactBox, SupplierPhoneBox, SupplierAddressBox, "Поставщик изменён");
    private void DeleteSupplier_Click(object sender, RoutedEventArgs e) => MarkDeleted(SuppliersGrid, "dbo.Поставщики", "Поставщик помечен на удаление");
    private void AddClient_Click(object sender, RoutedEventArgs e) => AddCounterparty("dbo.Клиенты", ClientNameBox, ClientInnBox, ClientContactBox, ClientPhoneBox, ClientAddressBox, "Клиент добавлен");
    private void UpdateClient_Click(object sender, RoutedEventArgs e) => UpdateCounterparty(ClientsGrid, "dbo.Клиенты", ClientNameBox, ClientInnBox, ClientContactBox, ClientPhoneBox, ClientAddressBox, "Клиент изменён");
    private void DeleteClient_Click(object sender, RoutedEventArgs e) => MarkDeleted(ClientsGrid, "dbo.Клиенты", "Клиент помечен на удаление");

    private void AddCounterparty(string table, TextBox nameBox, TextBox innBox, TextBox contactBox, TextBox phoneBox, TextBox addressBox, string status)
    {
        if (string.IsNullOrWhiteSpace(nameBox.Text))
        {
            Warn("Укажите наименование контрагента");
            return;
        }

        Database.ExecuteNonQuery($"""
            INSERT INTO {table} (Наименование, ИНН, Контакт, Телефон, Адрес)
            VALUES (@name, @inn, @contact, @phone, @address)
            """, P("@name", nameBox.Text.Trim()), P("@inn", innBox.Text.Trim()), P("@contact", contactBox.Text.Trim()), P("@phone", phoneBox.Text.Trim()), P("@address", addressBox.Text.Trim()));
        RefreshAll();
        SetStatus(status);
    }

    private void UpdateCounterparty(DataGrid grid, string table, TextBox nameBox, TextBox innBox, TextBox contactBox, TextBox phoneBox, TextBox addressBox, string status)
    {
        if (!SelectedId(grid, out var id)) return;
        if (string.IsNullOrWhiteSpace(nameBox.Text))
        {
            Warn("Укажите наименование контрагента");
            return;
        }

        Database.ExecuteNonQuery($"""
            UPDATE {table}
            SET Наименование=@name, ИНН=@inn, Контакт=@contact, Телефон=@phone, Адрес=@address
            WHERE ID=@id
            """, P("@id", id), P("@name", nameBox.Text.Trim()), P("@inn", innBox.Text.Trim()), P("@contact", contactBox.Text.Trim()), P("@phone", phoneBox.Text.Trim()), P("@address", addressBox.Text.Trim()));
        RefreshAll();
        SetStatus(status);
    }

    private void SuppliersGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => FillCounterpartyForm(SuppliersGrid, SupplierNameBox, SupplierInnBox, SupplierContactBox, SupplierPhoneBox, SupplierAddressBox);
    private void ClientsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => FillCounterpartyForm(ClientsGrid, ClientNameBox, ClientInnBox, ClientContactBox, ClientPhoneBox, ClientAddressBox);

    private static void FillCounterpartyForm(DataGrid grid, TextBox name, TextBox inn, TextBox contact, TextBox phone, TextBox address)
    {
        if (grid.SelectedItem is not DataRowView row) return;
        name.Text = S(row, "Наименование");
        inn.Text = S(row, "ИНН");
        contact.Text = S(row, "Контакт");
        phone.Text = S(row, "Телефон");
        address.Text = S(row, "Адрес");
    }

    private void AddReceiptLine_Click(object sender, RoutedEventArgs e)
    {
        if (ReceiptProductCombo.SelectedItem is not DataRowView product) { Warn("Выберите товар"); return; }
        if (!ReadDecimal(ReceiptQtyBox, "количество", out var qty) || !ReadDecimal(ReceiptPriceBox, "цена", out var price)) return;
        _receiptLines.Add(new InvoiceLine((int)product["ID"], S(product, "Наименование"), qty, price));
        UpdateReceiptTotal();
    }

    private void RemoveReceiptLine_Click(object sender, RoutedEventArgs e)
    {
        if (ReceiptLinesGrid.SelectedItem is InvoiceLine line) _receiptLines.Remove(line);
        UpdateReceiptTotal();
    }

    private void SaveReceipt_Click(object sender, RoutedEventArgs e)
    {
        if (_receiptLines.Count == 0) { Warn("Добавьте строки приходной накладной"); return; }
        if (!SelectedComboId(ReceiptSupplierCombo, "поставщика", out var supplierId)) return;
        var number = ReceiptNumberBox.Text.Trim();
        if (number.Length == 0) { Warn("Укажите номер накладной"); return; }
        var date = ReceiptDatePicker.SelectedDate ?? DateTime.Today;

        using var connection = new SqlConnection(Database.ConnectionString);
        connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var invoiceId = Convert.ToInt32(Scalar(connection, tx, """
                INSERT INTO dbo.ПриходныеНакладные (Номер, Дата, ПоставщикID)
                OUTPUT INSERTED.ID VALUES (@number, @date, @supplierId)
                """, P("@number", number), P("@date", date), P("@supplierId", supplierId)));

            foreach (var line in _receiptLines)
            {
                NonQuery(connection, tx, """
                    INSERT INTO dbo.СтрокиПрихода (НакладнаяID, ТоварID, Количество, ЦенаЗакупки)
                    VALUES (@invoiceId, @productId, @qty, @price);
                    UPDATE dbo.Товары
                    SET ТекущееКоличество = ТекущееКоличество + @qty,
                        ЦенаЗакупки = @price
                    WHERE ID = @productId;
                    """, P("@invoiceId", invoiceId), P("@productId", line.ProductId), P("@qty", line.Quantity), P("@price", line.Price));
            }

            tx.Commit();
            _receiptLines.Clear();
            ReceiptNumberBox.Text = $"П-{DateTime.Now:yyyyMMdd-HHmm}";
            RefreshAll();
            SetStatus("Приходная накладная проведена");
        }
        catch (Exception ex)
        {
            tx.Rollback();
            MessageBox.Show(ex.Message, "Ошибка проведения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AddSaleLine_Click(object sender, RoutedEventArgs e)
    {
        if (SaleProductCombo.SelectedItem is not DataRowView product) { Warn("Выберите товар"); return; }
        if (!ReadDecimal(SaleQtyBox, "количество", out var qty) || !ReadDecimal(SalePriceBox, "цена", out var price)) return;
        var stock = Convert.ToDecimal(product["ТекущееКоличество"]);
        var already = _saleLines.Where(x => x.ProductId == (int)product["ID"]).Sum(x => x.Quantity);
        if (qty + already > stock)
        {
            Warn($"Недостаточный остаток. Доступно: {stock - already:0.###}");
            return;
        }

        _saleLines.Add(new InvoiceLine((int)product["ID"], S(product, "Наименование"), qty, price));
        UpdateSaleTotal();
    }

    private void RemoveSaleLine_Click(object sender, RoutedEventArgs e)
    {
        if (SaleLinesGrid.SelectedItem is InvoiceLine line) _saleLines.Remove(line);
        UpdateSaleTotal();
    }

    private void SaveSale_Click(object sender, RoutedEventArgs e)
    {
        if (_saleLines.Count == 0) { Warn("Добавьте строки расходной накладной"); return; }
        if (!SelectedComboId(SaleClientCombo, "клиента", out var clientId)) return;
        var number = SaleNumberBox.Text.Trim();
        if (number.Length == 0) { Warn("Укажите номер накладной"); return; }
        var date = SaleDatePicker.SelectedDate ?? DateTime.Today;

        using var connection = new SqlConnection(Database.ConnectionString);
        connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            foreach (var line in _saleLines)
            {
                var stock = Convert.ToDecimal(Scalar(connection, tx, "SELECT ТекущееКоличество FROM dbo.Товары WITH (UPDLOCK) WHERE ID=@id", P("@id", line.ProductId)));
                if (line.Quantity > stock)
                {
                    throw new InvalidOperationException($"Недостаточный остаток товара \"{line.ProductName}\". Доступно: {stock:0.###}");
                }
            }

            var invoiceId = Convert.ToInt32(Scalar(connection, tx, """
                INSERT INTO dbo.РасходныеНакладные (Номер, Дата, КлиентID)
                OUTPUT INSERTED.ID VALUES (@number, @date, @clientId)
                """, P("@number", number), P("@date", date), P("@clientId", clientId)));

            foreach (var line in _saleLines)
            {
                NonQuery(connection, tx, """
                    INSERT INTO dbo.СтрокиРасхода (НакладнаяID, ТоварID, Количество, ЦенаПродажи)
                    VALUES (@invoiceId, @productId, @qty, @price);
                    UPDATE dbo.Товары
                    SET ТекущееКоличество = ТекущееКоличество - @qty,
                        ЦенаПродажи = @price
                    WHERE ID = @productId;
                    """, P("@invoiceId", invoiceId), P("@productId", line.ProductId), P("@qty", line.Quantity), P("@price", line.Price));
            }

            tx.Commit();
            _saleLines.Clear();
            SaleNumberBox.Text = $"Р-{DateTime.Now:yyyyMMdd-HHmm}";
            RefreshAll();
            SetStatus("Расходная накладная проведена");
        }
        catch (Exception ex)
        {
            tx.Rollback();
            MessageBox.Show(ex.Message, "Ошибка проведения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AddSupplierPayment_Click(object sender, RoutedEventArgs e)
    {
        if (!SelectedComboId(PaymentSupplierCombo, "поставщика", out var supplierId)) return;
        if (!ReadDecimal(SupplierPaymentAmountBox, "сумма оплаты", out var amount)) return;
        Database.ExecuteNonQuery("""
            INSERT INTO dbo.ПлатежиПоставщикам (Дата, ПоставщикID, Сумма)
            VALUES (@date, @id, @amount)
            """, P("@date", PaymentDatePicker.SelectedDate ?? DateTime.Today), P("@id", supplierId), P("@amount", amount));
        RefreshAll();
        SetStatus("Оплата поставщику записана");
    }

    private void AddClientPayment_Click(object sender, RoutedEventArgs e)
    {
        if (!SelectedComboId(PaymentClientCombo, "клиента", out var clientId)) return;
        if (!ReadDecimal(ClientPaymentAmountBox, "сумма оплаты", out var amount)) return;
        Database.ExecuteNonQuery("""
            INSERT INTO dbo.ПлатежиКлиентов (Дата, КлиентID, Сумма)
            VALUES (@date, @id, @amount)
            """, P("@date", PaymentDatePicker.SelectedDate ?? DateTime.Today), P("@id", clientId), P("@amount", amount));
        RefreshAll();
        SetStatus("Оплата от клиента записана");
    }

    private void StockReport_Click(object sender, RoutedEventArgs e)
    {
        _lastReportTitle = "Остатки товаров";
        ReportsGrid.ItemsSource = Database.Query("""
            SELECT Наименование, Артикул, ЕдИзм, ТекущееКоличество, ЦенаЗакупки, ЦенаПродажи,
                   ТекущееКоличество * ЦенаЗакупки AS СуммаЗакупки,
                   ТекущееКоличество * ЦенаПродажи AS СуммаПродажи
            FROM dbo.Товары
            WHERE ПометкаУдаления = 0
            ORDER BY Наименование
            """).DefaultView;
        ReportTextBox.Text = "Остатки товаров на текущую дату.";
    }

    private void MovementReport_Click(object sender, RoutedEventArgs e)
    {
        _lastReportTitle = "Движение товаров";
        ReportsGrid.ItemsSource = Database.Query("""
            SELECT t.Наименование,
                   ISNULL(p.Приход, 0) AS Приход,
                   ISNULL(s.Расход, 0) AS Расход,
                   ISNULL(p.СуммаПрихода, 0) AS СуммаПрихода,
                   ISNULL(s.СуммаРасхода, 0) AS СуммаРасхода
            FROM dbo.Товары t
            OUTER APPLY (
                SELECT SUM(sp.Количество) AS Приход, SUM(sp.Количество * sp.ЦенаЗакупки) AS СуммаПрихода
                FROM dbo.СтрокиПрихода sp
                JOIN dbo.ПриходныеНакладные pn ON pn.ID = sp.НакладнаяID
                WHERE sp.ТоварID = t.ID AND pn.Дата BETWEEN @from AND @to
            ) p
            OUTER APPLY (
                SELECT SUM(sr.Количество) AS Расход, SUM(sr.Количество * sr.ЦенаПродажи) AS СуммаРасхода
                FROM dbo.СтрокиРасхода sr
                JOIN dbo.РасходныеНакладные rn ON rn.ID = sr.НакладнаяID
                WHERE sr.ТоварID = t.ID AND rn.Дата BETWEEN @from AND @to
            ) s
            WHERE t.ПометкаУдаления = 0
            ORDER BY t.Наименование
            """, P("@from", FromDate()), P("@to", ToDate())).DefaultView;
        ReportTextBox.Text = $"Движение товаров за период {FromDate():dd.MM.yyyy} - {ToDate():dd.MM.yyyy}.";
    }

    private void BalancesReport_Click(object sender, RoutedEventArgs e)
    {
        _lastReportTitle = "Оборотно-сальдовая ведомость";
        ReportsGrid.ItemsSource = Database.Query("""
            SELECT N'Поставщик' AS Тип, s.Наименование,
                   ISNULL(pr.СуммаНакладных, 0) AS Начислено,
                   ISNULL(pay.СуммаПлатежей, 0) AS Оплачено,
                   ISNULL(pr.СуммаНакладных, 0) - ISNULL(pay.СуммаПлатежей, 0) AS Задолженность
            FROM dbo.Поставщики s
            OUTER APPLY (
                SELECT SUM(sp.Количество * sp.ЦенаЗакупки) AS СуммаНакладных
                FROM dbo.ПриходныеНакладные n JOIN dbo.СтрокиПрихода sp ON sp.НакладнаяID = n.ID
                WHERE n.ПоставщикID = s.ID
            ) pr
            OUTER APPLY (
                SELECT SUM(Сумма) AS СуммаПлатежей FROM dbo.ПлатежиПоставщикам WHERE ПоставщикID = s.ID
            ) pay
            WHERE s.ПометкаУдаления = 0
            UNION ALL
            SELECT N'Клиент', c.Наименование,
                   ISNULL(sl.СуммаНакладных, 0),
                   ISNULL(pay.СуммаПлатежей, 0),
                   ISNULL(sl.СуммаНакладных, 0) - ISNULL(pay.СуммаПлатежей, 0)
            FROM dbo.Клиенты c
            OUTER APPLY (
                SELECT SUM(sr.Количество * sr.ЦенаПродажи) AS СуммаНакладных
                FROM dbo.РасходныеНакладные n JOIN dbo.СтрокиРасхода sr ON sr.НакладнаяID = n.ID
                WHERE n.КлиентID = c.ID
            ) sl
            OUTER APPLY (
                SELECT SUM(Сумма) AS СуммаПлатежей FROM dbo.ПлатежиКлиентов WHERE КлиентID = c.ID
            ) pay
            WHERE c.ПометкаУдаления = 0
            ORDER BY Тип, Наименование
            """).DefaultView;
        ReportTextBox.Text = "Задолженность поставщикам показывает долг склада. Задолженность клиентов показывает долг клиентов перед складом.";
    }

    private void OverdueReport_Click(object sender, RoutedEventArgs e)
    {
        BalancesReport_Click(sender, e);
        _lastReportTitle = "Просроченная задолженность";
        ReportTextBox.Text = "Учебный отчёт показывает непогашенную задолженность. Для реального срока просрочки добавьте дату оплаты в договор или накладную.";
    }

    private void ReconciliationReport_Click(object sender, RoutedEventArgs e)
    {
        var type = (ReconciliationTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString();
        if (type == "Поставщик" && ReportSupplierCombo.SelectedItem is DataRowView supplier)
        {
            ShowSupplierAct((int)supplier["ID"], S(supplier, "Наименование"));
            return;
        }

        if (type == "Клиент" && ReportClientCombo.SelectedItem is DataRowView client)
        {
            ShowClientAct((int)client["ID"], S(client, "Наименование"));
            return;
        }

        Warn("Выберите контрагента для акта сверки");
    }

    private void ShowSupplierAct(int supplierId, string name)
    {
        _lastReportTitle = $"Акт сверки с поставщиком {name}";
        var table = Database.Query("""
            SELECT Дата, Документ, Начислено, Оплачено
            FROM (
                SELECT n.Дата, N'Приходная накладная ' + n.Номер AS Документ, SUM(s.Количество * s.ЦенаЗакупки) AS Начислено, CAST(0 AS DECIMAL(18,2)) AS Оплачено
                FROM dbo.ПриходныеНакладные n JOIN dbo.СтрокиПрихода s ON s.НакладнаяID = n.ID
                WHERE n.ПоставщикID = @id AND n.Дата BETWEEN @from AND @to
                GROUP BY n.Дата, n.Номер
                UNION ALL
                SELECT Дата, N'Оплата поставщику', CAST(0 AS DECIMAL(18,2)), Сумма
                FROM dbo.ПлатежиПоставщикам
                WHERE ПоставщикID = @id AND Дата BETWEEN @from AND @to
            ) x ORDER BY Дата, Документ
            """, P("@id", supplierId), P("@from", FromDate()), P("@to", ToDate()));
        ReportsGrid.ItemsSource = table.DefaultView;
        var debit = Sum(table, "Начислено");
        var credit = Sum(table, "Оплачено");
        ReportTextBox.Text = $"Акт сверки с поставщиком: {name}\nПериод: {FromDate():dd.MM.yyyy} - {ToDate():dd.MM.yyyy}\nНачислено: {debit:0.00}\nОплачено: {credit:0.00}\nКонечное сальдо: {debit - credit:0.00}";
    }

    private void ShowClientAct(int clientId, string name)
    {
        _lastReportTitle = $"Акт сверки с клиентом {name}";
        var table = Database.Query("""
            SELECT Дата, Документ, Начислено, Оплачено
            FROM (
                SELECT n.Дата, N'Расходная накладная ' + n.Номер AS Документ, SUM(s.Количество * s.ЦенаПродажи) AS Начислено, CAST(0 AS DECIMAL(18,2)) AS Оплачено
                FROM dbo.РасходныеНакладные n JOIN dbo.СтрокиРасхода s ON s.НакладнаяID = n.ID
                WHERE n.КлиентID = @id AND n.Дата BETWEEN @from AND @to
                GROUP BY n.Дата, n.Номер
                UNION ALL
                SELECT Дата, N'Оплата от клиента', CAST(0 AS DECIMAL(18,2)), Сумма
                FROM dbo.ПлатежиКлиентов
                WHERE КлиентID = @id AND Дата BETWEEN @from AND @to
            ) x ORDER BY Дата, Документ
            """, P("@id", clientId), P("@from", FromDate()), P("@to", ToDate()));
        ReportsGrid.ItemsSource = table.DefaultView;
        var debit = Sum(table, "Начислено");
        var credit = Sum(table, "Оплачено");
        ReportTextBox.Text = $"Акт сверки с клиентом: {name}\nПериод: {FromDate():dd.MM.yyyy} - {ToDate():dd.MM.yyyy}\nНачислено: {debit:0.00}\nОплачено: {credit:0.00}\nКонечное сальдо: {debit - credit:0.00}";
    }

    private void PrintReceipt_Click(object sender, RoutedEventArgs e)
    {
        var title = $"Приходная накладная {ReceiptNumberBox.Text}";
        PrintInvoice(title, "Поставщик", Display(ReceiptSupplierCombo), ReceiptDatePicker.SelectedDate ?? DateTime.Today, _receiptLines);
    }

    private void PrintSale_Click(object sender, RoutedEventArgs e)
    {
        var title = $"Расходная накладная {SaleNumberBox.Text}";
        PrintInvoice(title, "Клиент", Display(SaleClientCombo), SaleDatePicker.SelectedDate ?? DateTime.Today, _saleLines);
    }

    private void PrintReport_Click(object sender, RoutedEventArgs e)
    {
        var document = new FlowDocument();
        document.Blocks.Add(new Paragraph(new Run(_lastReportTitle)) { FontSize = 18, FontWeight = FontWeights.Bold });
        document.Blocks.Add(new Paragraph(new Run(ReportTextBox.Text)));
        PrintDocument(document, _lastReportTitle);
    }

    private static void PrintInvoice(string title, string counterpartyLabel, string counterparty, DateTime date, IEnumerable<InvoiceLine> lines)
    {
        var document = new FlowDocument();
        document.Blocks.Add(new Paragraph(new Run(title)) { FontSize = 18, FontWeight = FontWeights.Bold });
        document.Blocks.Add(new Paragraph(new Run($"Склад: оптовый склад\nДата: {date:dd.MM.yyyy}\n{counterpartyLabel}: {counterparty}")));

        var table = new Table();
        for (var i = 0; i < 5; i++) table.Columns.Add(new TableColumn());
        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        AddRow(group, "№", "Товар", "Кол-во", "Цена", "Сумма", true);
        var index = 1;
        decimal total = 0;
        foreach (var line in lines)
        {
            total += line.Amount;
            AddRow(group, index.ToString(), line.ProductName, line.Quantity.ToString("0.###"), line.Price.ToString("0.00"), line.Amount.ToString("0.00"), false);
            index++;
        }

        document.Blocks.Add(table);
        document.Blocks.Add(new Paragraph(new Run($"Итого: {total:0.00}\n\nОтпустил ____________________     Получил ____________________")));
        PrintDocument(document, title);
    }

    private static void PrintDocument(FlowDocument document, string description)
    {
        var printDialog = new PrintDialog();
        if (printDialog.ShowDialog() == true)
        {
            document.PageWidth = printDialog.PrintableAreaWidth;
            document.PageHeight = printDialog.PrintableAreaHeight;
            printDialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, description);
        }
    }

    private static void AddRow(TableRowGroup group, string c1, string c2, string c3, string c4, string c5, bool header)
    {
        var row = new TableRow();
        group.Rows.Add(row);
        foreach (var text in new[] { c1, c2, c3, c4, c5 })
        {
            row.Cells.Add(new TableCell(new Paragraph(new Run(text)))
            {
                BorderBrush = System.Windows.Media.Brushes.Gray,
                BorderThickness = new Thickness(0.5),
                Padding = new Thickness(4),
                FontWeight = header ? FontWeights.Bold : FontWeights.Normal
            });
        }
    }

    private void ReceiptProductCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReceiptProductCombo.SelectedItem is DataRowView row) ReceiptPriceBox.Text = S(row, "ЦенаЗакупки");
    }

    private void SaleProductCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SaleProductCombo.SelectedItem is DataRowView row) SalePriceBox.Text = S(row, "ЦенаПродажи");
    }

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source == MainTabs) SetStatus($"Раздел: {((TabItem)MainTabs.SelectedItem).Header}");
    }

    private void UpdateReceiptTotal() => ReceiptTotalText.Text = $"Итого: {_receiptLines.Sum(x => x.Amount):0.00}";
    private void UpdateSaleTotal() => SaleTotalText.Text = $"Итого: {_saleLines.Sum(x => x.Amount):0.00}";

    private void MarkDeleted(DataGrid grid, string table, string status)
    {
        if (!SelectedId(grid, out var id)) return;
        Database.ExecuteNonQuery($"UPDATE {table} SET ПометкаУдаления = 1 WHERE ID = @id", P("@id", id));
        RefreshAll();
        SetStatus(status);
    }

    private static object Scalar(SqlConnection connection, SqlTransaction tx, string sql, params SqlParameter[] parameters)
    {
        using var command = new SqlCommand(sql, connection, tx);
        command.Parameters.AddRange(parameters);
        return command.ExecuteScalar() ?? throw new InvalidOperationException("SQL-запрос не вернул значение");
    }

    private static void NonQuery(SqlConnection connection, SqlTransaction tx, string sql, params SqlParameter[] parameters)
    {
        using var command = new SqlCommand(sql, connection, tx);
        command.Parameters.AddRange(parameters);
        command.ExecuteNonQuery();
    }

    private static SqlParameter P(string name, object? value) => new(name, value ?? DBNull.Value);

    private static string S(DataRowView row, string column) => row[column] == DBNull.Value ? string.Empty : Convert.ToString(row[column], CultureInfo.CurrentCulture) ?? string.Empty;

    private static bool SelectedId(DataGrid grid, out int id)
    {
        id = 0;
        if (grid.SelectedItem is DataRowView row)
        {
            id = Convert.ToInt32(row["ID"]);
            return true;
        }

        MessageBox.Show("Выберите запись в таблице.", "Проверка ввода", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private static bool SelectedComboId(ComboBox combo, string caption, out int id)
    {
        id = 0;
        if (combo.SelectedItem is DataRowView row)
        {
            id = Convert.ToInt32(row["ID"]);
            return true;
        }

        MessageBox.Show($"Выберите {caption}.", "Проверка ввода", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private static bool ReadDecimal(TextBox box, string caption, out decimal value, bool allowZero = false)
    {
        if (decimal.TryParse(box.Text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value) ||
            decimal.TryParse(box.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out value))
        {
            if (allowZero ? value >= 0 : value > 0) return true;
        }

        MessageBox.Show($"Поле \"{caption}\" должно быть числом {(allowZero ? "не меньше 0" : "больше 0")}.", "Проверка ввода", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private static bool Warn(string message)
    {
        MessageBox.Show(message, "Проверка ввода", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private DateTime FromDate() => ReportFromPicker.SelectedDate ?? DateTime.Today.AddMonths(-1);
    private DateTime ToDate() => ReportToPicker.SelectedDate ?? DateTime.Today;

    private static decimal Sum(DataTable table, string column) =>
        table.AsEnumerable().Where(r => r[column] != DBNull.Value).Sum(r => r.Field<decimal>(column));

    private static string Display(ComboBox combo) =>
        combo.SelectedItem is DataRowView row ? S(row, "Наименование") : string.Empty;

    private void SetStatus(string text) => StatusText.Text = text;
}

public sealed record InvoiceLine(int ProductId, string ProductName, decimal Quantity, decimal Price)
{
    public decimal Amount => Quantity * Price;
}
