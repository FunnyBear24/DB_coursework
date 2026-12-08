using System.Text;

namespace ProductionApp.Common;

public static class CsvExport
{
    public static void SaveGrid(IWin32Window owner, DataGridView grid, string fileName)
    {
        using var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = fileName + ".csv", AddExtension = true };
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;
        try { WriteGrid(grid, dialog.FileName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { MessageBox.Show(owner, "Не удалось записать файл. Закройте его в Excel и проверьте доступ к папке."); }
    }
    public static void WriteGrid(DataGridView grid, string path)
    {
        var columns = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).ToArray();
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine(string.Join(";", columns.Select(c => Escape(c.HeaderText))));
        foreach (DataGridViewRow row in grid.Rows)
            if (!row.IsNewRow && row.Visible)
                writer.WriteLine(string.Join(";", columns.Select(c => Escape(Convert.ToString(row.Cells[c.Index].FormattedValue) ?? ""))));
    }
    private static string Escape(string value)
    {
        if (value.TrimStart().StartsWith('=') || value.TrimStart().StartsWith('+') || value.TrimStart().StartsWith('-') || value.TrimStart().StartsWith('@'))
            value = "'" + value; // Не выполнять значения из БД как формулы Excel.
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
