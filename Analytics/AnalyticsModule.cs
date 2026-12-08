using ProductionApp.Common;
namespace ProductionApp.Modules.Analytics;

public sealed class AnalyticsModule : IApplicationModule
{
    public Form CreateForm(string command, ModuleContext context)
    {
        if (!context.MenuItem.CanRead) throw new InvalidOperationException("Нет права просмотра аналитики.");
        if (command != "Dashboard") throw new NotSupportedException("Неизвестная команда аналитики.");
        return new AnalyticsForm(context);
    }
}
