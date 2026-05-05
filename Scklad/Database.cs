using System.Data;
using Microsoft.Data.SqlClient;

namespace Scklad;

public static class Database
{
    public const string DatabaseName = "SckladDb";
    public static string MasterConnectionString { get; } =
        "Data Source=localhost;Initial Catalog=master;Integrated Security=True;Trust Server Certificate=True;";

    public static string ConnectionString { get; } =
        $"Data Source=localhost;Initial Catalog={DatabaseName};Integrated Security=True;Trust Server Certificate=True;";

    public static void EnsureCreated()
    {
        using (var connection = new SqlConnection(MasterConnectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                IF DB_ID(N'{DatabaseName}') IS NULL
                BEGIN
                    CREATE DATABASE [{DatabaseName}];
                END
                """;
            command.ExecuteNonQuery();
        }

        ExecuteNonQuery(SchemaSql);
    }

    public static DataTable Query(string sql, params SqlParameter[] parameters)
    {
        using var connection = new SqlConnection(ConnectionString);
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        using var adapter = new SqlDataAdapter(command);
        var table = new DataTable();
        adapter.Fill(table);
        return table;
    }

    public static int ExecuteNonQuery(string sql, params SqlParameter[] parameters)
    {
        using var connection = new SqlConnection(ConnectionString);
        connection.Open();
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        return command.ExecuteNonQuery();
    }

    public static object? ExecuteScalar(string sql, params SqlParameter[] parameters)
    {
        using var connection = new SqlConnection(ConnectionString);
        connection.Open();
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        return command.ExecuteScalar();
    }

    private static string SchemaSql => """
        IF OBJECT_ID(N'dbo.СтрокиРасхода', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.Товары (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                Наименование NVARCHAR(200) NOT NULL,
                Артикул NVARCHAR(80) NULL,
                ЕдИзм NVARCHAR(30) NOT NULL DEFAULT N'шт',
                ЦенаЗакупки DECIMAL(18,2) NOT NULL DEFAULT 0,
                ЦенаПродажи DECIMAL(18,2) NOT NULL DEFAULT 0,
                ТекущееКоличество DECIMAL(18,3) NOT NULL DEFAULT 0,
                ПометкаУдаления BIT NOT NULL DEFAULT 0
            );

            CREATE TABLE dbo.Поставщики (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                Наименование NVARCHAR(200) NOT NULL,
                ИНН NVARCHAR(20) NULL,
                Контакт NVARCHAR(120) NULL,
                Телефон NVARCHAR(50) NULL,
                Адрес NVARCHAR(300) NULL,
                ПометкаУдаления BIT NOT NULL DEFAULT 0
            );

            CREATE TABLE dbo.Клиенты (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                Наименование NVARCHAR(200) NOT NULL,
                ИНН NVARCHAR(20) NULL,
                Контакт NVARCHAR(120) NULL,
                Телефон NVARCHAR(50) NULL,
                Адрес NVARCHAR(300) NULL,
                ПометкаУдаления BIT NOT NULL DEFAULT 0
            );

            CREATE TABLE dbo.ПриходныеНакладные (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                Номер NVARCHAR(50) NOT NULL,
                Дата DATE NOT NULL,
                ПоставщикID INT NOT NULL REFERENCES dbo.Поставщики(ID)
            );

            CREATE TABLE dbo.СтрокиПрихода (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                НакладнаяID INT NOT NULL REFERENCES dbo.ПриходныеНакладные(ID) ON DELETE CASCADE,
                ТоварID INT NOT NULL REFERENCES dbo.Товары(ID),
                Количество DECIMAL(18,3) NOT NULL,
                ЦенаЗакупки DECIMAL(18,2) NOT NULL
            );

            CREATE TABLE dbo.РасходныеНакладные (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                Номер NVARCHAR(50) NOT NULL,
                Дата DATE NOT NULL,
                КлиентID INT NOT NULL REFERENCES dbo.Клиенты(ID)
            );

            CREATE TABLE dbo.СтрокиРасхода (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                НакладнаяID INT NOT NULL REFERENCES dbo.РасходныеНакладные(ID) ON DELETE CASCADE,
                ТоварID INT NOT NULL REFERENCES dbo.Товары(ID),
                Количество DECIMAL(18,3) NOT NULL,
                ЦенаПродажи DECIMAL(18,2) NOT NULL
            );

            CREATE TABLE dbo.ПлатежиПоставщикам (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                Дата DATE NOT NULL,
                ПоставщикID INT NOT NULL REFERENCES dbo.Поставщики(ID),
                Сумма DECIMAL(18,2) NOT NULL
            );

            CREATE TABLE dbo.ПлатежиКлиентов (
                ID INT IDENTITY(1,1) PRIMARY KEY,
                Дата DATE NOT NULL,
                КлиентID INT NOT NULL REFERENCES dbo.Клиенты(ID),
                Сумма DECIMAL(18,2) NOT NULL
            );

            INSERT INTO dbo.Товары (Наименование, Артикул, ЕдИзм, ЦенаЗакупки, ЦенаПродажи, ТекущееКоличество)
            VALUES (N'Бумага офисная A4', N'A4-80', N'пач', 250, 320, 0),
                   (N'Папка-регистратор', N'PR-70', N'шт', 120, 180, 0);

            INSERT INTO dbo.Поставщики (Наименование, ИНН, Контакт, Телефон, Адрес)
            VALUES (N'ООО КанцОпт', N'6450000001', N'Иванов И.И.', N'+7 8452 00-00-01', N'Саратов, ул. Складская, 1');

            INSERT INTO dbo.Клиенты (Наименование, ИНН, Контакт, Телефон, Адрес)
            VALUES (N'ООО Ромашка', N'6450000002', N'Петров П.П.', N'+7 8452 00-00-02', N'Саратов, пр. Рабочий, 10');
        END
        """;
}
