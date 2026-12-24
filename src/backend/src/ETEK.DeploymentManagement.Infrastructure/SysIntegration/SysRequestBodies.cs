using System.Text.Json.Nodes;

namespace ETEK.DeploymentManagement.Infrastructure.SysIntegration;

/// <summary>
/// Request bodies copied field-for-field (names, casing, captured defaults) from
/// ETEK_SYS_API_Integration_Spec_v1.0.0 / 02_API_REQUEST_CONTRACTS.md. Only paging fields,
/// DepartmentId/SBUId (configurable), ProjectId and Date (dynamic) vary. Do not "clean up" fields.
/// </summary>
public static class SysRequestBodies
{
    public static JsonObject Project(SysIntegrationOptions o, int pageNumber) => new()
    {
        ["page"] = pageNumber, ["PageSize"] = o.ProjectPageSize, ["totalItems"] = 100, ["PageNumber"] = pageNumber,
        ["OrderBy"] = "CreateDate", ["OrderType"] = true, ["Id"] = "", ["Name"] = "", ["Code"] = "",
        ["SBUId"] = null, ["DepartmentId"] = o.DepartmentId, ["DateFrom"] = null, ["DateTo"] = null,
        ["Status"] = new JsonArray(), ["Note"] = "", ["search"] = "", ["CustomerTypeId"] = null,
        ["DateToV"] = null, ["DateFromV"] = null, ["CreateDate"] = "", ["Type"] = null,
        ["ProjectErrorStatus"] = null, ["EmployeeGroupId"] = null, ["SaleGroupId"] = null,
        ["ListId"] = new JsonArray(), ["ReportError"] = false, ["FavoriteStatus"] = null, ["CustomerName"] = null,
        ["IdPhongKinhDoanh"] = null, ["StatusReality"] = null, ["PaymentStatus"] = null, ["DocumentStatus"] = null,
        ["ErrorStatus"] = null,
    };

    public static JsonObject Solution(SysIntegrationOptions o, int pageNumber) =>
        SolutionLike(o, pageNumber, o.SolutionPageSize, 150);

    public static JsonObject CustomerRequirement(SysIntegrationOptions o, int pageNumber) =>
        SolutionLike(o, pageNumber, o.CustomerRequirementPageSize, 350);

    /// <summary>
    /// Body of reportsalegroup/GetChiTiet exactly as the SYS dashboard sends it for the funnel "View Report" (HAR 2026-12-24):
    /// { Year, SolutionDepartmentId, RowType, PageNumber, PageSize }. SolutionDepartmentId equals the configured DepartmentId (OBSERVED).
    /// </summary>
    public static JsonObject FunnelYckh(SysIntegrationOptions o, int year, int pageNumber) => new()
    {
        ["Year"] = year, ["SolutionDepartmentId"] = o.DepartmentId, ["RowType"] = "PIPELINE_ALL", ["PageNumber"] = pageNumber, ["PageSize"] = o.FunnelPageSize,
    };

    // /api/Solution/SearchSolution and /api/customer-requirement/search share the captured shape.
    private static JsonObject SolutionLike(SysIntegrationOptions o, int pageNumber, int pageSize, int totalItems) => new()
    {
        ["PageSize"] = pageSize, ["totalItems"] = totalItems, ["PageNumber"] = pageNumber,
        ["OrderBy"] = "Code", ["OrderType"] = true, ["Code"] = "", ["Name"] = "", ["ProjectId"] = "",
        ["DateToV"] = "", ["DateFromV"] = "", ["SBUId"] = o.SbuId, ["DepartmentId"] = o.DepartmentId, ["Status"] = null,
        ["totalenoughData"] = 2, ["totalStatus"] = 0, ["totalisenoughData"] = 110,
        ["TrangThaiDuyetDuToan"] = null, ["TrangThaiDuyetTaiLieu"] = null, ["StatusLate"] = null,
        ["DepartmentRequestId"] = "", ["PetitionerId"] = "",
        ["NgayBatDauDateToV"] = "", ["NgayBatDauDateFromV"] = "",
        ["NgayHoanThanhDuKienDateToV"] = "", ["NgayHoanThanhDuKienDateFromV"] = "",
        ["NgayCanGiaiPhapDateToV"] = "", ["NgayCanGiaiPhapDateFromV"] = "",
        ["TrangThaiGP"] = null, ["ActualDateTo"] = null, ["ActualDateFrom"] = null,
        ["NgayBatDauDateTo"] = null, ["NgayBatDauDateFrom"] = null,
        ["NgayHoanThanhDuKienDateTo"] = null, ["NgayHoanThanhDuKienDateFrom"] = null,
        ["NgayCanGiaiPhapDateTo"] = null, ["NgayCanGiaiPhapDateFrom"] = null,
    };

    /// <summary>
    /// Body of POST Employees/CoefficientEmployee exactly as the SYS web app builds it (read from its published JavaScript):
    /// { Date, SBUId, DepartmentId, Code, Year, ProjectId, ModuleGroupId }. Response list is in "ListData".
    /// </summary>
    public static JsonObject EmployeeCoefficient(SysIntegrationOptions o, int year) => new()
    {
        ["Date"] = "", ["SBUId"] = o.SbuId, ["DepartmentId"] = o.DepartmentId, ["Code"] = "", ["Year"] = year, ["ProjectId"] = "", ["ModuleGroupId"] = "",
    };

    /// <summary>
    /// ProjectId is the SYS project Id; Date is "now" (the workflow's 2026-04-29 sample is historical).
    /// DateStart/DateEnd were the malformed "undefined-undefined-undefined" in the export: sent as null.
    /// PROVISIONAL: the valid value is unconfirmed and needs a safe read-only live test.
    /// </summary>
    public static JsonObject ProjectPlan(string sysProjectId, DateTimeOffset nowUtc) => new()
    {
        ["ProjectId"] = sysProjectId, ["Date"] = nowUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"),
        ["SbuId"] = "", ["DepartmentId"] = "", ["EmployeeCode"] = "", ["DateToV"] = "", ["DateFromV"] = "",
        ["DateStartV"] = "", ["DateEndV"] = "", ["ModuleCode"] = "", ["ModuleContactCode"] = "",
        ["StartDateStatus"] = null, ["DoneRatio"] = null, ["Status"] = "",
        ["ContractStartDateToV"] = null, ["ContractStartDateFromV"] = null,
        ["ContractDueDateToV"] = null, ["ContractDueDateFromV"] = null,
        ["PlanStartDateToV"] = null, ["PlanStartDateFromV"] = null,
        ["PlanDueDateToV"] = null, ["PlanDueDateFromV"] = null,
        ["EmployeeId"] = "", ["WorkProgress"] = "", ["StageId"] = "", ["ImplementingAgenciesCode"] = "",
        ["WorkClassify"] = "", ["PlanStatus"] = "", ["WorkStatus"] = "", ["DateFrom"] = null, ["DateTo"] = null,
        ["DoneType"] = 0, ["Done"] = 0, ["DateStart"] = null, ["DateEnd"] = null,
        ["ContractStartDate"] = null, ["ContractDueDate"] = null, ["PlanStartDate"] = null, ["PlanDueDate"] = null,
    };
}
