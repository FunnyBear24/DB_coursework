using ProductionApp.Common;
namespace ProductionApp.Modules.Warehouse;

public sealed class WarehouseModule : IApplicationModule
{
    public Form CreateForm(string command, ModuleContext context)
    {
        if (!context.MenuItem.CanRead) throw new InvalidOperationException("Нет права просмотра.");
        return command switch
        {
            "RawMaterialRequest" => new TableEditorForm(ReferenceDefinitions.Get(command), context),
            "ToolRequest" => new RelatedRecordsForm("Заявки на инструменты", ReferenceDefinitions.Get(command), context,
                new RelatedTable("ToolRequestItem", 19, "tool_request_id"), new RelatedTable("RequestProcessing", 20, "tool_request_id")),
            "MaterialWarehouses" or "Warehouse" => new WarehouseContentsForm(false, context),
            "ToolWarehouses" or "CentralToolWarehouse" => new WarehouseContentsForm(true, context),
            "ToolInstance" => new TableEditorForm(ReferenceDefinitions.Get(command), context),
            "RawMaterialRequestItem" or "ToolRequestItem" or "RequestProcessing" or "ToolIssue" =>
                new TableEditorForm(ReferenceDefinitions.Get(command), context),
            _ => throw new NotSupportedException("Неизвестная складская команда.")
        };
    }
}
