namespace ETEK.DeploymentManagement.Application.Sys;

/// <summary>Display-ready One Page Report: the page, the clipboard copy and the Excel file render the same values.</summary>
public sealed record ReportKpi(string Label, string Value, string Tone = "blue");
public sealed record ReportBarRow(string Label, IReadOnlyList<double> Values);
public sealed record ReportBars(string Title, IReadOnlyList<string> Series, IReadOnlyList<ReportBarRow> Rows, string Kind = "column");   // column | stacked | funnel | donut | stages
public sealed record ReportTable(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);
public sealed record ReportSection(string Title, IReadOnlyList<ReportKpi> Kpis, IReadOnlyList<ReportBars> Charts, IReadOnlyList<ReportTable> Tables);
public sealed record ReportDepartment(string Id, string Name, int Requirements, bool Selected);
public sealed record OnePageReport(string Title, int Year, int Week, string Today, IReadOnlyList<ReportDepartment> Departments, IReadOnlyList<ReportSection> Sections, IReadOnlyList<string>? Warnings = null);
