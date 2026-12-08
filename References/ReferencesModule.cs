using ProductionApp.Common;
namespace ProductionApp.Modules.References;

// Модуль справочников открывает общую форму для команды из меню БД.
public sealed class ReferencesModule : IApplicationModule
{
    public Form CreateForm(string command, ModuleContext context)
    {
        // Старые записи меню остаются рабочими до ручной миграции БД.
        // Складские формы фактически реализованы в Warehouse.dll и загружаются явно.
        if (command is "Warehouse" or "CentralToolWarehouse" or "ToolInstance")
            return ModuleLoader.CreateForm("Warehouse.dll", command, context);
        if (command is not ("Detail" or "Workshop" or "Operation" or "RawMaterial" or "Tool"))
            throw new NotSupportedException("Неизвестная команда справочника.");
        if (!ReferenceDefinitions.TryGet(command, out var definition))
            throw new NotSupportedException($"Команда справочника «{command}» не настроена.");
        return new TableEditorForm(definition, context);
    }
}
