using System.Data;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Npgsql;
using ProductionApp.Common;
namespace ProductionApp.Modules.Documents;

internal static class ReadOnlySql
{
    // SQL передаётся значением параметра встроенной функции PostgreSQL, а не конкатенируется.
    // SPI внутри функции запрещает COMMIT/ROLLBACK. Режим READ ONLY закрепляем до пользовательского SQL.
    public static async Task<DataTable> ExecuteAsync(DatabaseService database, string sql)
    {
        if (string.IsNullOrWhiteSpace(sql) || sql.Length > 20000) throw new ArgumentException("Введите SQL-запрос длиной до 20000 символов.");
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var setup = new NpgsqlCommand("SET TRANSACTION READ ONLY; SET LOCAL statement_timeout='5s'; SELECT count(*) FROM pg_catalog.pg_class", connection, transaction))
            await setup.ExecuteNonQueryAsync();
        await using var command = new NpgsqlCommand("SELECT pg_catalog.query_to_xml_and_xmlschema(@sql, true, false, '')::text", connection, transaction);
        command.Parameters.AddWithValue("sql", sql);
        var xml = Convert.ToString(await command.ExecuteScalarAsync()) ?? "";
        await transaction.RollbackAsync();
        if (xml.Length > 8_000_000) throw new ArgumentException("Результат слишком большой. Добавьте WHERE или LIMIT.");
        var document = XDocument.Parse(xml);
        XNamespace xsd = "http://www.w3.org/2001/XMLSchema";
        var fields = document.Descendants(xsd + "complexType").FirstOrDefault(x => (string?)x.Attribute("name") == "RowType")?
            .Descendants(xsd + "element").ToArray() ?? [];
        var table = new DataTable();
        foreach (var field in fields)
        {
            string name = XmlConvert.DecodeName((string)field.Attribute("name")!);
            if (table.Columns.Contains(name)) throw new ArgumentException("Задайте разные псевдонимы столбцам результата.");
            string? type = document.Descendants(xsd + "simpleType").FirstOrDefault(t => (string?)t.Attribute("name") == (string?)field.Attribute("type"))?
                .Element(xsd + "restriction")?.Attribute("base")?.Value;
            // PostgreSQL описывает NUMERIC без xsd:restriction. Сохраняем числовую сортировку.
            if (type is null && (string?)field.Attribute("type") is "NUMERIC" or "DECIMAL") type = "xsd:decimal";
            table.Columns.Add(name, type switch
            {
                "xsd:short" => typeof(short), "xsd:int" => typeof(int), "xsd:long" => typeof(long),
                "xsd:decimal" => typeof(decimal), "xsd:double" or "xsd:float" => typeof(double),
                "xsd:boolean" => typeof(bool), "xsd:date" or "xsd:dateTime" => typeof(DateTime), _ => typeof(string)
            });
        }
        foreach (var row in document.Root!.Elements("row").Take(1000))
        {
            var values = fields.Select((field, index) =>
            {
                var cell = row.Element((string)field.Attribute("name")!);
                if (cell is null || (string?)cell.Attribute(XName.Get("nil", "http://www.w3.org/2001/XMLSchema-instance")) == "true") return DBNull.Value;
                return Convert.ChangeType(cell.Value, table.Columns[index].DataType, CultureInfo.InvariantCulture);
            }).ToArray();
            table.Rows.Add(values);
        }
        return table;
    }
}
