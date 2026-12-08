using ProductionApp.Common;
namespace ProductionApp.Modules.Documents;
public sealed class DocumentsModule : IApplicationModule
{
    public Form CreateForm(string command, ModuleContext context)
    {
        if (!context.MenuItem.CanRead) throw new InvalidOperationException("Нет права просмотра документов.");
        if (command is "CustomQuery" or "Reports" || ReportDefinitions.All.Any(r => r.Command == command))
            return new DocumentsForm(command, context);
        throw new NotSupportedException("Неизвестная команда документов.");
    }
}
