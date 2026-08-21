namespace Notification.API.Services;

/// <summary>
/// Stands in for a real email provider. The point of this service in the demo is to
/// show that a completely independent consumer can react to the saga's outcome
/// without the saga knowing anything about it - so writing to the log is enough.
/// </summary>
public class EmailSender
{
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(ILogger<EmailSender> logger) => _logger = logger;

    public Task SendAsync(string subject, string body, Guid orderId, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "EMAIL SENT | OrderId={OrderId} | Subject=\"{Subject}\" | Body=\"{Body}\"",
            orderId, subject, body);

        return Task.CompletedTask;
    }
}
