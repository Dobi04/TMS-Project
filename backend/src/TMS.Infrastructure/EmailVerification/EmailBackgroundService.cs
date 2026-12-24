using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TMS.Application.Interfaces.Communication;

namespace TMS.Infrastructure.EmailVerification;

/// <summary>Sends queued emails one by one and retries when the mail server fails.</summary>
public sealed class EmailBackgroundService(
    EmailQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<EmailBackgroundService> logger,
    TimeProvider timeProvider) : BackgroundService
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken))
            await SendWithRetryAsync(message, stoppingToken);
    }

    // The address and the code are left out of the logs on purpose.
    private async Task SendWithRetryAsync(EmailMessage message, CancellationToken stoppingToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                timeout.CancelAfter(SendTimeout);
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IEmailSender>()
                    .SendEmailAsync(message.To, message.Subject, message.HtmlBody, timeout.Token);
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                if (attempt > RetryDelays.Length)
                {
                    logger.LogError(ex, "Email was not sent after {Attempts} attempts: {Subject}", attempt, message.Subject);
                    return;
                }

                logger.LogWarning(ex, "Email attempt {Attempt} failed, trying again: {Subject}", attempt, message.Subject);
                await Task.Delay(RetryDelays[attempt - 1], timeProvider, stoppingToken);
            }
        }
    }
}
