using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreightFlow.Web.Services;

/// <summary>
/// Stand-in for authentication. A real deployment would read the signed-in user from
/// HttpContext.User (ASP.NET Core Identity or Microsoft Entra ID); because every service depends on
/// ICurrentUser rather than on this class, swapping it later changes ONE line in Program.cs.
/// </summary>
public sealed class ConfiguredCurrentUser(IConfiguration configuration) : ICurrentUser
{
    public string Name { get; } = configuration["DemoUser"] ?? "Demo User";
}

/// <summary>Turns NotFoundException (thrown by services) into a 404 response for every page.</summary>
public sealed class NotFoundExceptionFilter : IAsyncPageFilter
{
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is NotFoundException)
        {
            executed.Result = new NotFoundResult();
            executed.ExceptionHandled = true;
        }
    }
}

/// <summary>One-shot messages shown at the top of the next page (stored in TempData across the redirect).</summary>
public static class FlashMessages
{
    public static void Success(this PageModel page, string message) => page.TempData["Success"] = message;
    public static void Error(this PageModel page, string message) => page.TempData["Error"] = message;
}

/// <summary>Bootstrap CSS classes and display text for statuses, kept in one place.</summary>
public static class Display
{
    public static string Badge(WorkOrderPriority priority) => priority switch
    {
        WorkOrderPriority.Critical => "text-bg-danger",
        WorkOrderPriority.High => "text-bg-warning",
        WorkOrderPriority.Medium => "text-bg-info",
        _ => "text-bg-secondary"
    };

    public static string Badge(WorkOrderStatus status) => status switch
    {
        WorkOrderStatus.Open => "text-bg-light border",
        WorkOrderStatus.Assigned => "text-bg-primary",
        WorkOrderStatus.InProgress => "text-bg-warning",
        WorkOrderStatus.Completed => "text-bg-success",
        _ => "text-bg-secondary"
    };

    public static string Label(WorkOrderStatus status) => status == WorkOrderStatus.InProgress ? "In progress" : status.ToString();

    public static string Label(WorkOrderType type) => type switch
    {
        WorkOrderType.PreventiveMaintenance => "Preventive maintenance",
        WorkOrderType.SafetyCheck => "Safety check",
        WorkOrderType.TireService => "Tire service",
        _ => type.ToString()
    };

    public static (string Text, string Css) Availability(Trailer trailer) => (trailer.IsInYard, trailer.ServiceStatus) switch
    {
        (true, ServiceStatus.InService) => ("Available", "text-bg-success"),
        (true, ServiceStatus.OutOfService) => ("Out of service", "text-bg-danger"),
        (false, ServiceStatus.OutOfService) => ("Off site · out of service", "text-bg-danger"),
        _ => ("Off site", "text-bg-secondary")
    };

    public static string Label(YardLocationType type) => type switch
    {
        YardLocationType.DockDoor => "Dock doors",
        YardLocationType.RepairBay => "Repair bays",
        _ => "Parking"
    };

    public static string Ago(DateTimeOffset at, DateTimeOffset now)
    {
        var span = now - at;
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} h ago";
        return $"{(int)span.TotalDays} d ago";
    }

    public static string When(DateTimeOffset at) => at.ToString("yyyy-MM-dd HH:mm") + " UTC";
}
