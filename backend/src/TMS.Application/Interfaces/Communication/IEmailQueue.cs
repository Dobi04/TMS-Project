namespace TMS.Application.Interfaces.Communication;

public sealed record EmailMessage(string To, string Subject, string HtmlBody);

/// <summary>Accepts an email for background delivery, so a request never waits for the mail server.</summary>
public interface IEmailQueue
{
    void Enqueue(EmailMessage message);
}
