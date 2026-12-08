using ProductionApp.Common;
namespace ProductionApp.Modules.Production;

public sealed class ProductionModule : IApplicationModule
{
    public Form CreateForm(string command, ModuleContext context)
    {
        if (!context.MenuItem.CanRead) throw new InvalidOperationException("Нет права просмотра.");
        if (command is "WorkshopNomenclature" or "WorkshopSpecialization")
            return new SelectedTabsForm("Номенклатура цехов", "Workshop", "number", context,
                new("WorkshopNomenclature", 11, "workshop_id"), new("WorkshopSpecialization", 13, "workshop_id"));
        if (command is "DetailOperation" or "TechnologyCards")
            return new TechnologyCardsForm(context);
        if (command is "WorkOrder" or "RawMaterialConsumption" or "OperationEquipment")
            return new TableEditorForm(ReferenceDefinitions.Get(command), context);
        throw new NotSupportedException("Неизвестная производственная команда.");
    }
}
