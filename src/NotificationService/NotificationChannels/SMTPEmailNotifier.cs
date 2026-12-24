using Polly.Retry;

namespace Pitstop.NotificationService.NotificationChannels;

public class SMTPEmailNotifier : IEmailNotifier
{
    private const int MAX_RETRY_ATTEMPTS = 3;
    private static readonly TimeSpan DEFAULT_RETRY_DELAY = TimeSpan.FromSeconds(2);

    private readonly string _smtpServer;
    private readonly int _smtpPort;
    private readonly string _userName;
    private readonly string _password;
    private readonly ResiliencePipeline _retryPipeline;

    /// <param name="retryDelay">Delay between send attempts. Defaults to 2 seconds; tests pass a zero delay.</param>
    public SMTPEmailNotifier(string smtpServer, int smtpPort, string userName, string password,
        TimeSpan? retryDelay = null)
    {
        _smtpServer = smtpServer;
        _smtpPort = smtpPort;
        _userName = userName;
        _password = password;

        // An async pipeline is required here: a sync policy around SendMailAsync only sees the creation
        // of the Task, never the exception thrown while the mail is actually being sent.
        // Only SmtpException is retried. Anything else (e.g. an invalid address) won't succeed on a retry.
        _retryPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<SmtpException>(),
                MaxRetryAttempts = MAX_RETRY_ATTEMPTS,
                Delay = retryDelay ?? DEFAULT_RETRY_DELAY,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    Log.Warning(args.Outcome.Exception,
                        "Error sending notification mail. Retry {Attempt} of {MaxAttempts} in {Delay}.",
                        args.AttemptNumber + 1, MAX_RETRY_ATTEMPTS, args.RetryDelay);
                    return default;
                }
            })
            .Build();
    }

    /// <summary>
    /// Sends the mail, retrying on SMTP errors. When all attempts fail, the last exception is
    /// rethrown so the caller knows the notification was not sent.
    /// </summary>
    public async Task SendEmailAsync(string to, string from, string subject, string body)
    {
        NetworkCredential credentials = new NetworkCredential(_userName, _password);

        using MailMessage mailMessage = new MailMessage();
        mailMessage.From = new MailAddress(from);
        mailMessage.To.Add(to);
        mailMessage.Body = body;
        mailMessage.Subject = subject;

        await _retryPipeline.ExecuteAsync(
            async cancellationToken => await SendMailAsync(mailMessage, credentials, cancellationToken));

        Log.Information("Notification mail sent to {Recipient}.", to);
    }

    /// <summary>
    /// Performs a single send attempt over SMTP. A new SmtpClient is used per attempt, so a failed
    /// connection is never reused.
    /// </summary>
    /// <remarks>
    /// Virtual so tests can replace the network call with a fake (SmtpClient itself can't be mocked).
    /// </remarks>
    protected virtual async Task SendMailAsync(MailMessage message, NetworkCredential credentials,
        CancellationToken cancellationToken)
    {
        using SmtpClient client = new SmtpClient(_smtpServer, _smtpPort);
        client.UseDefaultCredentials = false;
        client.Credentials = credentials;
        await client.SendMailAsync(message, cancellationToken);
    }
}
