using ProductionApp.Common;

namespace ProductionApp.Modules.Help;

// Руководство и сведения о программе открываются через тот же договор EXE + DLL.
public sealed class HelpModule : IApplicationModule
{
    public Form CreateForm(string command, ModuleContext context)
    {
        if (!context.MenuItem.CanRead) throw new InvalidOperationException("Нет права просмотра справки.");
        if (command is not ("UserGuide" or "About")) throw new NotSupportedException("Неизвестная команда справки.");
        return command == "UserGuide" ? new UserGuideForm() : new HelpForm();
    }
}
