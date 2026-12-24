using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using TMS.Application.Interfaces.Communication;

namespace TMS.Infrastructure.EmailVerification;

/// <summary>Holds emails in memory. Emails waiting during a restart are lost; the user can request a new code.</summary>
public sealed class EmailQueue(ILogger<EmailQueue> logger) : IEmailQueue
{
    private const int Capacity = 1000;
    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(Capacity);

    public ChannelReader<EmailMessage> Reader => _channel.Reader;

    public void Enqueue(EmailMessage message)
    {
        if (!_channel.Writer.TryWrite(message))
            logger.LogError("Email queue is full, so an email was dropped: {Subject}", message.Subject);
    }
}
