using System.Reflection;
using ProductionApp.Common;

namespace ProductionApp.Common;

// Параметры загрузки поступают из разрешённого пункта меню PostgreSQL.
public static class ModuleLoader
{
    public static Form CreateForm(string assemblyFileName, string command, ModuleContext context)
    {
        // Загружаем только DLL из папки Modules рядом с головным EXE.
        if (string.IsNullOrWhiteSpace(assemblyFileName)
            || Path.GetFileName(assemblyFileName) != assemblyFileName
            || !string.Equals(Path.GetExtension(assemblyFileName), ".dll", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Укажите имя DLL без пути.", nameof(assemblyFileName));

        string path = Path.Combine(AppContext.BaseDirectory, "Modules", assemblyFileName);
        if (!File.Exists(path))
            throw new FileNotFoundException("Файл модуля не найден.", path);

        Assembly assembly = Assembly.LoadFrom(path);
        // В DLL находится реализация общего интерфейса; function_name из БД передаётся ей как команда.
        Type? type = assembly.GetTypes().FirstOrDefault(candidate =>
            typeof(IApplicationModule).IsAssignableFrom(candidate) && !candidate.IsAbstract && !candidate.IsInterface);
        if (type is null)
            throw new InvalidOperationException("В DLL не найден класс, реализующий IApplicationModule.");

        var module = (IApplicationModule)Activator.CreateInstance(type)!;
        return module.CreateForm(command, context);
    }
}
