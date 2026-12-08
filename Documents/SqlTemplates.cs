namespace ProductionApp.Modules.Documents;

internal sealed record SqlTemplate(string Name, string Description, string Sql);

// Это примеры текста для SQL-редактора. Выполнение всегда отдельно, под ролью пользователя.
internal static class SqlTemplates
{
    public static readonly SqlTemplate[] All =
    [
        new("1. Детали и цены", "Показывает код, наименование и текущую цену каждой детали. Строки упорядочены по коду.", """
            SELECT code AS "Код детали", name AS "Наименование", unit_price AS "Цена за единицу"
            FROM public.detail
            ORDER BY code;
            """),
        new("2. Производственные наряды", "Показывает номер, дату оформления, плановое количество деталей и срок выполнения каждого наряда. Строки упорядочены по дате: сначала новые наряды.", """
            SELECT id AS "Номер наряда", order_date AS "Дата оформления",
                   detail_count AS "Количество деталей", completion_period AS "Срок выполнения, дней"
            FROM public.work_order
            ORDER BY order_date DESC;
            """),
        new("3. Остатки материалов", "Показывает наименование, единицу измерения и имеющееся количество каждого материала. Строки упорядочены по наименованию.", """
            SELECT name AS "Материал", measurement_unit AS "Единица измерения", count AS "Остаток"
            FROM public.raw_material
            ORDER BY name;
            """)
    ];
}
