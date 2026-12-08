using System.Data;
using System.Globalization;
using Npgsql;
using NpgsqlTypes;

namespace ProductionApp.Common;

// Запросы и проверка значений отделены от размещения элементов формы.
public sealed partial class TableEditorForm
{
    private async Task InitializeAsync()
    {
        if (!context.MenuItem.CanRead) { message.Text = "Нет права просмотра справочника."; return; }
        SetBusy(true);
        try
        {
            await LoadColumnInfoAsync();
            await LoadLookupsAsync();
            BuildEditors();
            BuildGridColumns();
            if (ShowInstanceNumber)
                filterColumn.SelectedItem = filterColumn.Items.Cast<FieldChoice>().First(c => c.Name == "received_at");
            UpdateFilterControls();
            var initialFilter = definition.FilterValue;
            await LoadRowsAsync();
            if (!Equals(initialFilter, definition.FilterValue)) await LoadRowsAsync();
            ready = true;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        { ShowDatabaseError(ex); }
        finally { SetBusy(false); }
    }

    private async Task LoadColumnInfoAsync()
    {
        const string sql = """
            SELECT column_name, data_type, is_nullable, column_default, is_identity, is_generated,
                   character_maximum_length, numeric_precision, numeric_scale
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = @table
            ORDER BY ordinal_position
            """;
        await using var connection = await context.Database.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("table", definition.Table);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            columns[reader.GetString(0)] = new ColumnInfo(reader.GetString(1), reader.GetString(2) == "YES",
                !reader.IsDBNull(3), reader.GetString(4) == "YES", reader.GetString(5) != "NEVER",
                reader.IsDBNull(6) ? null : reader.GetInt32(6), reader.IsDBNull(7) ? null : reader.GetInt32(7),
                reader.IsDBNull(8) ? null : reader.GetInt32(8));
        foreach (var name in definition.Columns.Select(c => c.Name).Prepend("id"))
            if (!columns.ContainsKey(name))
                throw new InvalidOperationException("Не удалось прочитать описание полей справочника. Проверьте структуру таблицы и права чтения.");
    }

    private async Task LoadLookupsAsync()
    {
        var current = new Dictionary<string, List<LookupItem>>();
        foreach (var column in definition.Columns.Where(x => x.LookupTable is not null))
        {
            // Сначала проверяем права. JOIN с недоступными таблицами не используется.
            const string checkSql = """
                SELECT has_column_privilege(current_user, @table, @id_column, 'SELECT')
                   AND has_column_privilege(current_user, @table, @label_column, 'SELECT')
                """;
            await using var connection = await context.Database.OpenConnectionAsync();
            await using var check = new NpgsqlCommand(checkSql, connection);
            check.Parameters.AddWithValue("table", "public." + column.LookupTable);
            check.Parameters.AddWithValue("id_column", "id");
            check.Parameters.AddWithValue("label_column", column.LookupLabel!);
            if (!Convert.ToBoolean(await check.ExecuteScalarAsync())) continue;
            // Для документов номер полезнее вместе с датой или номером родительского документа.
            // Дополнительные столбцы читаются только при наличии соответствующих прав.
            var description = column.LookupTable switch
            {
                "work_order" => ("order_date", "id::text || ' от ' || to_char(order_date, 'DD.MM.YYYY')"),
                "raw_material_request" => ("request_date", "id::text || ' от ' || to_char(request_date, 'DD.MM.YYYY')"),
                "tool_request" => ("work_order_id", "id::text || ', наряд № ' || work_order_id::text"),
                "tool_request_item" => ("tool_request_id", "id::text || ', заявка № ' || tool_request_id::text"),
                "tool_instance" => ("received_at", "id::text || ' от ' || to_char(received_at, 'DD.MM.YYYY')"),
                _ => ("", "")
            };
            string label = Quote(column.LookupLabel!);
            if (column.LookupLabel == "id" && description.Item1.Length > 0)
            {
                await using var extra = new NpgsqlCommand("SELECT pg_catalog.has_column_privilege(current_user, @table, @column, 'SELECT')", connection);
                extra.Parameters.AddWithValue("table", "public." + column.LookupTable); extra.Parameters.AddWithValue("column", description.Item1);
                if (Convert.ToBoolean(await extra.ExecuteScalarAsync())) label = description.Item2;
            }
            await using var command = new NpgsqlCommand(
                $"SELECT id, {label} FROM public.{Quote(column.LookupTable!)} ORDER BY {Quote(column.LookupLabel!)}", connection);
            await using var reader = await command.ExecuteReaderAsync();
            var items = new List<LookupItem> { new(null, "(не выбрано)") };
            while (await reader.ReadAsync())
                items.Add(new LookupItem(reader.GetValue(0), (column.LookupLabel == "id" ? column.Label + " № " : "")
                    + (Convert.ToString(reader.GetValue(1), CultureInfo.CurrentCulture) ?? "")));
            current[column.Name] = items;
        }
        // Заменяем подписи целиком только после успешного чтения. Старые номера не остаются в кэше.
        lookups.Clear();
        foreach (var pair in current) lookups[pair.Key] = pair.Value;
    }


    private async Task LoadRowsAsync()
    {
        // Связанный объект могли переименовать на другой вкладке той же формы.
        // Перечитываем подписи и списки вместе со строками, не меняя сохранённые связи.
        bool reloadLookups = ready && definition.Columns.Any(c => c.LookupTable is not null);
        if (reloadLookups) await LoadLookupsAsync();
        string names = "id, " + string.Join(", ", definition.Columns.Select(c => Quote(c.Name)));
        await using var connection = await context.Database.OpenConnectionAsync();
        string filter = definition.FilterColumn is null || definition.ShowAllParents ? "" : definition.FilterValue is null ? " WHERE FALSE"
            : $" WHERE {Quote(definition.FilterColumn)} = @parent";
        await using var command = new NpgsqlCommand($"SELECT {names} FROM public.{Quote(definition.Table)}{filter} ORDER BY id", connection);
        if (definition.FilterColumn is not null && definition.FilterValue is not null && !definition.ShowAllParents)
            command.Parameters.AddWithValue("parent", definition.FilterValue);
        await using var reader = await command.ExecuteReaderAsync();
        var table = new DataTable();
        table.Load(reader);
        if (reloadLookups)
        {
            changing = true;
            try
            {
                fieldErrors.Clear();
                foreach (Control field in editorPanel.Controls.Cast<Control>().ToArray()) field.Dispose();
                editorPanel.Controls.Clear(); editors.Clear();
                BuildEditors();
            }
            finally { changing = false; }
        }
        records = table;
        ApplySearch();
    }


    private async Task SaveAsync()
    {
        if (!ready || busy || !editing || (adding ? !context.MenuItem.CanWrite : selectedId is null || !context.MenuItem.CanEdit)) return;
        if (definition.FilterColumn is not null && definition.FilterValue is null && !definition.ShowAllParents) return;
        if (adding && definition.ShowAllParents) return;
        try
        {
            // Полная проверка значений выполняется до открытия соединения и выполнения INSERT/UPDATE.
            fieldErrors.Clear();
            var values = new List<(ReferenceColumn Column, object? Value)>();
            foreach (var column in definition.Columns)
            {
                var info = columns[column.Name];
                if (info.IsGenerated || info.IsIdentity) continue;
                object? value;
                try
                {
                    value = ReadEditorValue(column);
                    if (value is null && !info.Nullable && (!adding || !info.HasDefault))
                        throw new FormatException(IsDate(info.DataType) ? DateError : $"Поле «{column.Label}» обязательно для заполнения.");
                    if (column.Name is "unit_price" or "count" or "actual_detail_count" or "issued_count" && value is not null && Convert.ToDecimal(value) < 0)
                        throw new FormatException($"Поле «{column.Label}» не может быть отрицательным.");
                    if (column.Name == "count" && definition.Table != "raw_material" && value is not null && Convert.ToDecimal(value) == 0)
                        throw new FormatException($"Поле «{column.Label}» должно быть больше нуля.");
                    if (column.Name is "number" or "average_duration" or "detail_count" or "completion_period" or "issuing_employee_number" or "service_worker_number"
                        && value is not null && Convert.ToDecimal(value) <= 0)
                        throw new FormatException($"Поле «{column.Label}» должно быть больше нуля.");
                }
                catch (Exception ex) when (ex is FormatException or OverflowException)
                {
                    message.Text = ex is OverflowException ? "Число выходит за допустимый диапазон." : ex.Message;
                    if (editors.TryGetValue(column.Name, out var editor))
                    {
                        fieldErrors.SetError(editor, message.Text);
                        editorHost.ScrollControlIntoView(editor.Parent!); editor.Focus();
                    }
                    return;
                }
                if (adding && value is null && info.HasDefault) continue;
                values.Add((column, value));
            }
            object? Value(string name) => values.FirstOrDefault(v => v.Column.Name == name).Value;
            if (definition.Command == "WorkOrder" && Value("completed_at") is DateOnly completed && Value("order_date") is DateOnly ordered && completed < ordered)
            { message.Text = "Дата завершения не может быть раньше даты оформления."; return; }
            if (definition.Command == "WorkOrder" && Value("completed_at") is not null && Value("actual_detail_count") is null)
            { message.Text = "Для завершённого наряда заполните фактическое количество деталей."; return; }
            if (definition.Command == "ToolIssue" && Value("returned_at") is DateOnly returned && Value("issued_at") is DateOnly issued && returned < issued)
            { message.Text = "Дата возврата не может быть раньше даты выдачи."; return; }
            string sql;
            if (adding)
                sql = values.Count == 0 ? $"INSERT INTO public.{Quote(definition.Table)} DEFAULT VALUES"
                    : $"INSERT INTO public.{Quote(definition.Table)} (" + string.Join(", ", values.Select(v => Quote(v.Column.Name)))
                      + ") VALUES (" + string.Join(", ", values.Select((_, i) => "@p" + i)) + ")";
            else
            {
                if (values.Count == 0) { message.Text = "Нет полей для изменения."; return; }
                sql = $"UPDATE public.{Quote(definition.Table)} SET " +
                    string.Join(", ", values.Select((v, i) => Quote(v.Column.Name) + " = @p" + i)) + " WHERE id = @id";
            }
            SetBusy(true);
            if (!await HasCurrentPermissionAsync(adding ? "insert" : "update")) return;
            await using (var connection = await context.Database.OpenConnectionAsync())
            {
                await using var transaction = await connection.BeginTransactionAsync();
                // У трёх таблиц связей пока нет UNIQUE пары в БД. Сериализуем изменения нашего приложения
                // и проверяем пару внутри той же транзакции, не меняя структуру базы.
                if (definition.Command is "WorkshopNomenclature" or "WorkshopSpecialization" or "DetailOperation")
                {
                    await using var lockCommand = new NpgsqlCommand("SELECT pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtextextended(@table, 0))", connection, transaction);
                    lockCommand.Parameters.AddWithValue("table", definition.Table); await lockCommand.ExecuteNonQueryAsync();
                    string where = string.Join(" AND ", values.Select((v, i) => Quote(v.Column.Name) + " = @p" + i));
                    await using var duplicate = new NpgsqlCommand($"SELECT EXISTS(SELECT 1 FROM public.{Quote(definition.Table)} WHERE {where} AND id <> @id)", connection, transaction);
                    for (int i = 0; i < values.Count; i++) duplicate.Parameters.AddWithValue("p" + i, values[i].Value!);
                    duplicate.Parameters.AddWithValue("id", adding ? -1 : selectedId!);
                    if (Convert.ToBoolean(await duplicate.ExecuteScalarAsync())) { message.Text = "Такая связь уже существует."; return; }
                }
                await using var command = new NpgsqlCommand(sql, connection, transaction);
                for (int i = 0; i < values.Count; i++)
                {
                    // Для PostgreSQL date передаём именно date, включая пустое значение.
                    var parameter = new NpgsqlParameter("p" + i, ParameterType(columns[values[i].Column.Name].DataType));
                    parameter.Value = values[i].Value ?? DBNull.Value;
                    command.Parameters.Add(parameter);
                }
                if (!adding) command.Parameters.AddWithValue("id", selectedId!);
                int affected = await command.ExecuteNonQueryAsync();
                if (affected == 0) { message.Text = "Запись уже удалена или недоступна. Откройте раздел заново."; return; }
                await transaction.CommitAsync();
            }
            dirty = false;
            await LoadRowsAsync();
            message.Text = "Запись сохранена.";
        }
        catch (FormatException ex) { message.Text = ex.Message; }
        catch (OverflowException) { message.Text = "Введённое число слишком велико для данного поля."; }
        catch (NpgsqlException ex) { ShowDatabaseError(ex); }
        finally { SetBusy(false); }
    }

    private object? ReadEditorValue(ReferenceColumn column)
    {
        if (column.Name == definition.FilterColumn) return definition.ShowAllParents
            ? selectedRow?[column.Name] is DBNull ? null : selectedRow?[column.Name] : definition.FilterValue;
        // Без чтения связанного справочника нельзя назначать произвольный ID.
        // Существующую связь сохраняем, просмотр остальных разрешённых полей остаётся доступен.
        if (column.LookupTable is not null && !lookups.ContainsKey(column.Name))
        {
            if (adding && !columns[column.Name].Nullable)
                throw new FormatException($"Нельзя заполнить поле «{column.Label}»: нет доступа к связанному справочнику. Права автоматически не расширяются.");
            return adding ? null : selectedRow?[column.Name] is DBNull ? null : selectedRow?[column.Name];
        }
        object? raw = EditorRawValue(column.Name);
        if (raw is null || raw is string empty && string.IsNullOrWhiteSpace(empty)) return null;
        if (raw is not string input) return raw;
        var info = columns[column.Name];
        if (IsDate(info.DataType))
        {
            if (!DateOnly.TryParseExact(input, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new FormatException(DateError);
            return info.DataType == "date" ? date : info.DataType == "timestamp with time zone"
                ? DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc)
                : date.ToDateTime(TimeOnly.MinValue);
        }
        string value = input.Trim();
        if (info.MaxLength is int length && value.Length > length)
            throw new FormatException($"Поле «{column.Label}»: допустимо не более {length} символов.");
        try
        {
            object result = info.DataType switch
            {
                "smallint" => short.Parse(value, CultureInfo.CurrentCulture),
                "integer" => int.Parse(value, CultureInfo.CurrentCulture),
                "bigint" => long.Parse(value, CultureInfo.CurrentCulture),
                "numeric" or "decimal" or "money" => decimal.Parse(value, CultureInfo.CurrentCulture),
                "real" => float.Parse(value, CultureInfo.CurrentCulture),
                "double precision" => double.Parse(value, CultureInfo.CurrentCulture),
                "boolean" => bool.Parse(value),
                "time without time zone" or "interval" => TimeSpan.Parse(value, CultureInfo.CurrentCulture),
                "uuid" => Guid.Parse(value),
                _ => value
            };
            if (result is decimal number && info.DataType == "numeric" && info.Precision is int precision && info.Scale is int scale)
            {
                if (scale >= 0 && scale <= 28 && decimal.Round(number, scale) != number)
                    throw new FormatException($"Поле «{column.Label}»: допустимо {scale} знаков после запятой.");
                if (precision - scale is >= 0 and < 29 && Math.Abs(number) >= (decimal)Math.Pow(10, precision - scale))
                    throw new FormatException($"Поле «{column.Label}»: число выходит за допустимый диапазон.");
            }
            return result;
        }
        catch (FormatException) { throw new FormatException($"Проверьте тип и допустимое значение поля «{column.Label}»."); }
    }

    private static bool IsDate(string type) => type is "date" or "timestamp without time zone" or "timestamp with time zone";

    private static NpgsqlDbType ParameterType(string type) => type switch
    {
        "date" => NpgsqlDbType.Date,
        "timestamp without time zone" => NpgsqlDbType.Timestamp,
        "timestamp with time zone" => NpgsqlDbType.TimestampTz,
        "smallint" => NpgsqlDbType.Smallint, "integer" => NpgsqlDbType.Integer, "bigint" => NpgsqlDbType.Bigint,
        "numeric" or "decimal" => NpgsqlDbType.Numeric, "money" => NpgsqlDbType.Money,
        "real" => NpgsqlDbType.Real, "double precision" => NpgsqlDbType.Double,
        "boolean" => NpgsqlDbType.Boolean, "interval" => NpgsqlDbType.Interval,
        "time without time zone" => NpgsqlDbType.Time, "uuid" => NpgsqlDbType.Uuid,
        _ => NpgsqlDbType.Text
    };

    private async Task DeleteAsync()
    {
        if (!ready || busy || !context.MenuItem.CanDelete || selectedId is null || !ConfirmDiscard()) return;
        object deletingId = selectedId;
        if (MessageBox.Show(this, "Удалить выбранную запись?", "Подтверждение удаления",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        string? result = null;
        bool failed = false;
        SetBusy(true);
        try
        {
            if (!await HasCurrentPermissionAsync("delete")) { result = message.Text; failed = true; return; }
            await using (var connection = await context.Database.OpenConnectionAsync())
            await using (var command = new NpgsqlCommand($"DELETE FROM public.{Quote(definition.Table)} WHERE id = @id", connection))
            {
                command.Parameters.AddWithValue("id", deletingId);
                int affected = await command.ExecuteNonQueryAsync();
                if (affected == 0) { result = "Запись не удалена: она уже отсутствует или недоступна. Откройте раздел заново."; failed = true; return; }
            }
            dirty = false;
            await LoadRowsAsync();
            result = "Запись удалена.";
        }
        catch (PostgresException ex) when (ex.SqlState == "23503")
        {
            result = definition.Command switch
            {
                "Warehouse" => "Нельзя удалить склад: он используется в материалах или заявках.",
                "CentralToolWarehouse" => "Нельзя удалить инструментальный склад: он используется в инструментах или обработке заявок.",
                "Workshop" => "Нельзя удалить цех: он используется в производственных данных или заявках.",
                _ => "Нельзя удалить запись: она используется в других данных."
            };
            failed = true;
        }
        catch (NpgsqlException ex) { ShowDatabaseError(ex); result = message.Text; failed = true; }
        finally
        {
            SetBusy(false);
            if (result is not null)
            {
                message.Text = result;
                viewport.ScrollControlIntoView(message);
                if (failed) MessageBox.Show(this, result, "Запись не удалена", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    private async Task<bool> HasCurrentPermissionAsync(string action)
    {
        var entries = await context.Database.GetMenuAsync(context.User.Id);
        var current = entries.FirstOrDefault(p => p.Id == context.MenuItem.Id);
        bool allowed = current is not null && action switch { "insert" => current.CanWrite, "update" => current.CanEdit, "delete" => current.CanDelete, _ => false };
        if (!allowed) message.Text = "Право на это действие отозвано. Откройте форму повторно.";
        return allowed;
    }

    private void ShowDatabaseError(Exception ex)
    {
        message.Text = ex is PostgresException postgres ? postgres.SqlState switch
        {
            "23505" => definition.Command == "ToolIssue" ? "Экземпляр уже находится в активной выдаче. Сначала зарегистрируйте его возврат." : "Запись с таким уникальным значением уже существует.",
            "23503" => definition.Command == "ToolIssue" ? "Экземпляр и позиция заявки должны относиться к выбранному типу инструмента. Проверьте связанные записи." : "Запись используется в других данных или связанный объект не найден.",
            "23502" => "Не заполнено обязательное поле.",
            "23514" => "Значение не соответствует допустимым условиям для этого поля.",
            "22001" => "Введённый текст слишком длинный.",
            "22003" => "Число выходит за допустимый диапазон.",
            "22007" or "22008" => DateError,
            "22P02" => "Значение не соответствует типу поля.",
            "42501" => "У пользователя нет права на эту операцию. Проверьте также права на последовательность ID.",
            "P0001" => definition.Command == "ToolIssue" ? "Проверьте дату поступления и период выдачи: экземпляр не должен быть выдан одновременно дважды." : "Введённые значения нарушают правило проверки данных в базе.",
            _ => "Не удалось выполнить операцию. Проверьте введённые данные и ограничения таблицы."
        } : ex is InvalidOperationException ? ex.Message : "Не удалось выполнить запрос. Проверьте подключение к PostgreSQL.";
    }

    private static string Quote(string identifier)
    {
        if (identifier.Length == 0 || identifier.Any(c => !char.IsLetterOrDigit(c) && c != '_'))
            throw new ArgumentException("Недопустимое имя столбца.");
        return "\"" + identifier + "\"";
    }

}

