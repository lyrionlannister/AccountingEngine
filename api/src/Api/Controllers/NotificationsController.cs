using System.ComponentModel.DataAnnotations;
using Accounting.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

/// <summary>Recordatorios del usuario en la empresa activa: propios y asignados a él.</summary>
[ApiController]
[Authorize]
[Tags("Notifications")]
[Route("api/companies/{companyPublicId:guid}/reminders")]
public sealed class RemindersController(RemindersService reminders) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReminderDto>>> List(CancellationToken ct) =>
        Ok(await reminders.ListAsync(ct));

    [HttpPost]
    public async Task<ActionResult<ReminderDto>> Create([FromBody] ReminderBody body, CancellationToken ct) =>
        Ok(await reminders.CreateAsync(body.ToInput(), ct));

    [HttpPut("{publicId:guid}")]
    public async Task<ActionResult<ReminderDto>> Edit(Guid publicId, [FromBody] ReminderBody body, CancellationToken ct) =>
        Ok(await reminders.EditAsync(publicId, body.ToInput(), ct));

    [HttpPost("{publicId:guid}/complete")]
    public async Task<ActionResult<ReminderDto>> Complete(Guid publicId, CancellationToken ct) =>
        Ok(await reminders.CompleteAsync(publicId, ct));

    [HttpPost("{publicId:guid}/cancel")]
    public async Task<ActionResult<ReminderDto>> Cancel(Guid publicId, CancellationToken ct) =>
        Ok(await reminders.CancelAsync(publicId, ct));

    [HttpPost("{publicId:guid}/snooze")]
    public async Task<ActionResult<ReminderDto>> Snooze(Guid publicId, [FromBody] SnoozeBody body, CancellationToken ct) =>
        Ok(await reminders.SnoozeAsync(publicId, body.Option, ct));

    public sealed record ReminderBody(
        [Required, MaxLength(200)] string Title,
        [MaxLength(2000)] string? Detail,
        [Required] DateTimeOffset DueAtUtc,
        [Required, MaxLength(60)] string TimeZoneId,
        string Recurrence = "None",
        bool Urgent = false,
        Guid? AssignedUserPublicId = null,
        bool KeepAssignee = false)
    {
        public ReminderInput ToInput() => new(Title, Detail, DueAtUtc, TimeZoneId, Recurrence, Urgent, AssignedUserPublicId, KeepAssignee);
    }

    public sealed record SnoozeBody([Required] string Option);
}

/// <summary>Notificaciones in-app y preferencias del usuario en la empresa activa.</summary>
[ApiController]
[Authorize]
[Tags("Notifications")]
[Route("api/companies/{companyPublicId:guid}/notifications")]
public sealed class NotificationsController(NotificationsService notifications) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> List([FromQuery] int take = 50, CancellationToken ct = default) =>
        Ok(await notifications.ListAsync(take, ct));

    [HttpGet("unread-count")]
    public async Task<ActionResult<object>> UnreadCount(CancellationToken ct) =>
        Ok(new { count = await notifications.UnreadCountAsync(ct) });

    [HttpPost("{publicId:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid publicId, CancellationToken ct)
    {
        await notifications.MarkReadAsync(publicId, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await notifications.MarkAllReadAsync(ct);
        return NoContent();
    }

    [HttpGet("preferences")]
    public async Task<ActionResult<NotificationPreferenceDto>> Preferences(CancellationToken ct) =>
        Ok(await notifications.GetPreferencesAsync(ct));

    [HttpPut("preferences")]
    public async Task<ActionResult<NotificationPreferenceDto>> UpdatePreferences(
        [FromBody] PreferenceBody body, CancellationToken ct) =>
        Ok(await notifications.UpdatePreferencesAsync(new NotificationPreferenceDto(
            body.TimeZoneId, body.QuietFrom, body.QuietUntil, body.RemindersEnabled, body.SystemEnabled), ct));

    public sealed record PreferenceBody(
        [Required, MaxLength(60)] string TimeZoneId,
        string? QuietFrom,
        string? QuietUntil,
        bool RemindersEnabled = true,
        bool SystemEnabled = true);
}
