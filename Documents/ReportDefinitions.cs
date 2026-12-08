namespace ProductionApp.Modules.Documents;

internal sealed record ReportDefinition(int Id, string Command, string Title, string Sql, bool WorkshopParameter = false, bool DetailParameter = false);

internal static class ReportDefinitions
{
    public static readonly ReportDefinition[] All =
    [
        new(30, "WorkshopMaterials", "Операции и нормативные материалы цеха", """
            SELECT w.number AS "Цех", o.name AS "Операция", r.name AS "Материал",
                   r.measurement_unit AS "Единица", c.count AS "Норма на единицу"
            FROM public.workshop w JOIN public.workshop_specialization s ON s.workshop_id=w.id
            JOIN public.operation o ON o.id=s.operation_id
            JOIN public.raw_material_consumption c ON c.operation_id=o.id
            JOIN public.raw_material r ON r.id=c.raw_material_id
            WHERE (@number=0 OR w.number=@number) ORDER BY w.number,o.name,r.name
            """, true),
        new(31, "ToolStatistics", "Востребованность инструментов по заявкам", """
            SELECT t.name AS "Тип инструмента", SUM(i.count) AS "Запрошено, шт.",
                   COUNT(DISTINCT q.work_order_id) AS "Различных нарядов"
            FROM public.tool t JOIN public.tool_request_item i ON i.tool_id=t.id
            JOIN public.tool_request q ON q.id=i.tool_request_id
            JOIN public.work_order w ON w.id=q.work_order_id
            WHERE w.order_date BETWEEN @from AND @to
            GROUP BY t.id,t.name ORDER BY COUNT(DISTINCT q.work_order_id) DESC,t.name
            """),
        new(32, "OrdersByPeriod", "Наряды за период и запрошенные инструменты", """
            SELECT w.id AS "Наряд", w.order_date AS "Дата оформления", d.name AS "Деталь",
                   s.number AS "Цех", w.detail_count AS "План, шт.", t.name AS "Тип инструмента", i.count AS "Запрошено, шт."
            FROM public.work_order w JOIN public.detail d ON d.id=w.detail_id
            JOIN public.workshop s ON s.id=w.workshop_id
            LEFT JOIN public.tool_request q ON q.work_order_id=w.id
            LEFT JOIN public.tool_request_item i ON i.tool_request_id=q.id
            LEFT JOIN public.tool t ON t.id=i.tool_id
            WHERE w.order_date BETWEEN @from AND @to ORDER BY w.order_date,w.id,t.name
            """),
        new(33, "MaterialStatistics", "Материалы по заявкам и зарегистрированным выдачам", """
            SELECT r.name AS "Материал", r.measurement_unit AS "Единица",
                   SUM(i.count) AS "Запрошено", SUM(i.issued_count) AS "Зарегистрировано выданным",
                   COUNT(DISTINCT q.work_order_id) AS "Различных нарядов"
            FROM public.raw_material r JOIN public.raw_material_request_item i ON i.raw_material_id=r.id
            JOIN public.raw_material_request q ON q.id=i.raw_material_request_id
            WHERE q.request_date BETWEEN @from AND @to
            GROUP BY r.id,r.name,r.measurement_unit ORDER BY SUM(i.count) DESC,r.name
            """),
        new(34, "ProductTools", "Инструменты для изготовления деталей", """
            SELECT d.code AS "Код детали", d.name AS "Деталь", o.name AS "Операция",
                   t.name AS "Тип инструмента", e.count AS "Необходимое количество"
            FROM public.detail d JOIN public.detail_operation x ON x.detail_id=d.id
            JOIN public.operation o ON o.id=x.operation_id
            JOIN public.operation_equipment e ON e.operation_id=o.id
            JOIN public.tool t ON t.id=e.tool_id
            WHERE (@code='' OR d.code=@code) ORDER BY d.code,o.name,t.name
            """, false, true),
        new(35, "ProductionReport", "План и зарегистрированный выпуск по цехам", """
            SELECT s.number AS "Номер цеха", s.name AS "Цех", d.name AS "Деталь",
                   SUM(w.detail_count) AS "Запланировано, шт.",
                   SUM(w.actual_detail_count) FILTER (WHERE w.completed_at IS NOT NULL) AS "Подтверждённый выпуск, шт."
            FROM public.work_order w JOIN public.workshop s ON s.id=w.workshop_id
            JOIN public.detail d ON d.id=w.detail_id
            WHERE w.order_date BETWEEN @from AND @to
            GROUP BY s.number,s.name,d.id,d.name ORDER BY s.number,d.name
            """),
        new(36, "LastBatch", "Последняя завершённая партия каждой детали", """
            SELECT DISTINCT ON (d.id) d.code AS "Код", d.name AS "Деталь", w.id AS "Наряд",
                   w.completed_at AS "Дата завершения", w.actual_detail_count AS "Фактически, шт.",
                   d.unit_price AS "Текущая цена", w.actual_detail_count*d.unit_price AS "Стоимость по текущей цене",
                   (SELECT COUNT(DISTINCT x.operation_id) FROM public.detail_operation x WHERE x.detail_id=d.id) AS "Операций в карте"
            FROM public.work_order w JOIN public.detail d ON d.id=w.detail_id
            WHERE w.completed_at IS NOT NULL AND w.actual_detail_count IS NOT NULL
              AND (@code='' OR d.code=@code)
            ORDER BY d.id,w.completed_at DESC,w.id DESC
            """, false, true)
    ];
}
