namespace ProductionApp.Common;

// Здесь перечислены только разрешённые для этого модуля таблицы и столбцы.
public sealed record ReferenceColumn(string Name, string Label, string? LookupTable = null, string? LookupLabel = null, string? Hint = null);
public sealed record ReferenceDefinition(string Command, string Table, string Title, IReadOnlyList<ReferenceColumn> Columns,
    string? FilterColumn = null, object? FilterValue = null, bool ShowAllParents = false);

public static class ReferenceDefinitions
{
    private static readonly ReferenceColumn[] Detail =
    [
        new("code", "Код"), new("name", "Наименование"), new("description", "Описание"), new("unit_price", "Цена за единицу")
    ];
    private static readonly ReferenceColumn[] Workshop =
    [
        new("number", "Номер"), new("name", "Наименование"), new("description", "Описание"),
        new("service_worker_number", "Табельный номер обслуживающего рабочего", Hint: "Необязательный реквизит цеха из согласованной модели БД. Это номер обслуживающего сотрудника; отдельного справочника работников в базе нет.")
    ];
    private static readonly ReferenceColumn[] Operation =
    [
        new("name", "Наименование"), new("description", "Описание"), new("average_duration", "Средняя длительность"), new("drawing_number", "Номер чертежа")
    ];
    private static readonly ReferenceColumn[] Warehouse = [new("number", "Номер склада")];
    private static readonly ReferenceColumn[] RawMaterial =
    [
        new("name", "Наименование"), new("measurement_unit", "Единица измерения"), new("description", "Описание"),
        new("count", "Количество"), new("warehouse_id", "Склад", "warehouse", "number")
    ];
    private static readonly ReferenceColumn[] CentralToolWarehouse = [new("number", "Номер инструментального склада")];
    private static readonly ReferenceColumn[] Tool =
    [
        new("name", "Наименование"), new("description", "Описание"),
        new("central_tool_warehouse_id", "Центральный инструментальный склад", "central_tool_warehouse", "number")
    ];
    private static readonly ReferenceColumn[] ToolInstance =
    [
        new("tool_id", "Инструмент", "tool", "name"), new("received_at", "Дата поступления")
    ];

    private static readonly IReadOnlyDictionary<string, ReferenceDefinition> Items =
        new Dictionary<string, ReferenceDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["WorkOrder"] = new("WorkOrder", "work_order", "Производственные наряды", [new("order_date", "Дата оформления"), new("detail_count", "Количество деталей"), new("completion_period", "Срок выполнения, дней"), new("detail_id", "Деталь", "detail", "name"), new("workshop_id", "Цех", "workshop", "number"), new("completed_at", "Дата завершения"), new("actual_detail_count", "Фактическое количество")]),
            ["WorkshopNomenclature"] = new("WorkshopNomenclature", "workshop_nomenclature", "Выпускаемые детали", [new("workshop_id", "Цех", "workshop", "number"), new("detail_id", "Деталь", "detail", "name")]),
            ["WorkshopSpecialization"] = new("WorkshopSpecialization", "workshop_specialization", "Выполняемые операции", [new("workshop_id", "Цех", "workshop", "number"), new("operation_id", "Операция", "operation", "name")]),
            ["DetailOperation"] = new("DetailOperation", "detail_operation", "Операции изготовления", [new("detail_id", "Деталь", "detail", "name"), new("operation_id", "Операция", "operation", "name")]),
            ["RawMaterialConsumption"] = new("RawMaterialConsumption", "raw_material_consumption", "Нормы расхода материалов", [new("operation_id", "Операция", "operation", "name"), new("raw_material_id", "Материал", "raw_material", "name"), new("count", "Норма расхода на единицу")]),
            ["OperationEquipment"] = new("OperationEquipment", "operation_equipment", "Оснащение операции", [new("operation_id", "Операция", "operation", "name"), new("tool_id", "Тип инструмента", "tool", "name"), new("count", "Требуемое количество")]),
            ["RawMaterialRequest"] = new("RawMaterialRequest", "raw_material_request", "Заявки на сырьё", [new("request_date", "Дата заявки"), new("count", "Количество в заявке"), new("issuing_employee_number", "Номер ответственного"), new("warehouse_id", "Склад", "warehouse", "number"), new("work_order_id", "Наряд", "work_order", "id"), new("operation_id", "Операция", "operation", "name")]),
            ["RawMaterialRequestItem"] = new("RawMaterialRequestItem", "raw_material_request_item", "Позиции заявки на сырьё", [new("raw_material_request_id", "Заявка", "raw_material_request", "id"), new("raw_material_id", "Материал", "raw_material", "name"), new("count", "Запрошено"), new("issued_count", "Выдано")]),
            ["ToolRequest"] = new("ToolRequest", "tool_request", "Заявки на инструменты", [new("work_order_id", "Наряд", "work_order", "id"), new("workshop_id", "Цех", "workshop", "number"), new("count", "Количество в заявке")]),
            ["ToolRequestItem"] = new("ToolRequestItem", "tool_request_item", "Позиции заявки на инструменты", [new("tool_request_id", "Заявка", "tool_request", "id"), new("tool_id", "Тип инструмента", "tool", "name"), new("count", "Количество")]),
            ["RequestProcessing"] = new("RequestProcessing", "request_processing", "Обработка инструментальной заявки", [new("tool_request_id", "Заявка", "tool_request", "id"), new("central_tool_warehouse_id", "Инструментальный склад", "central_tool_warehouse", "number"), new("processing_date", "Дата обработки")]),
            ["ToolIssue"] = new("ToolIssue", "tool_issue", "Выдача и возврат инструментов", [new("tool_instance_id", "Номер экземпляра", "tool_instance", "id"), new("tool_request_item_id", "Позиция заявки", "tool_request_item", "id"), new("tool_id", "Тип инструмента", "tool", "name"), new("issued_at", "Дата выдачи"), new("returned_at", "Дата возврата")]),
            ["Detail"] = new("Detail", "detail", "Детали", Detail),
            ["Workshop"] = new("Workshop", "workshop", "Цеха", Workshop),
            ["Operation"] = new("Operation", "operation", "Операции", Operation),
            ["Warehouse"] = new("Warehouse", "warehouse", "Склады", Warehouse),
            ["RawMaterial"] = new("RawMaterial", "raw_material", "Сырьё и материалы", RawMaterial),
            ["CentralToolWarehouse"] = new("CentralToolWarehouse", "central_tool_warehouse", "Центральные инструментальные склады", CentralToolWarehouse),
            ["Tool"] = new("Tool", "tool", "Инструменты", Tool),
            ["ToolInstance"] = new("ToolInstance", "tool_instance", "Экземпляры инструментов", ToolInstance)
        };

    public static bool TryGet(string command, out ReferenceDefinition definition) => Items.TryGetValue(command, out definition!);
    public static ReferenceDefinition Get(string command) => Items.TryGetValue(command, out var item)
        ? item : throw new NotSupportedException("Неизвестная команда таблицы.");
}
