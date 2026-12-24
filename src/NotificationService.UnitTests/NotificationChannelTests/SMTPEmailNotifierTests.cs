using System.Net;
using System.Net.Mail;

namespace Pitstop.NotificationService.UnitTests.NotificationChannelTests;

[TestClass]
public class SMTPEmailNotifierTests
{
    private const string USER_NAME = "notification-user";
    private const string PASSWORD = "notification-password";

    [TestMethod]
    public async Task SendEmail_Should_Use_The_Configured_Credentials_And_Message_Fields()
    {
        // arrange
        var sut = new FakeSMTPEmailNotifier(failuresBeforeSuccess: 0);

        // act
        await sut.SendEmailAsync("customer@example.com", "noreply@pitstop.nl", "Reminder", "Body");

        // assert
        Assert.AreEqual(1, sut.Attempts);
        Assert.AreEqual(USER_NAME, sut.LastCredentials.UserName);
        Assert.AreEqual(PASSWORD, sut.LastCredentials.Password);
        Assert.AreEqual("customer@example.com", sut.LastTo);
        Assert.AreEqual("noreply@pitstop.nl", sut.LastFrom);
        Assert.AreEqual("Reminder", sut.LastSubject);
    }

    [TestMethod]
    public async Task SendEmail_Should_Retry_When_Sending_Fails_Transiently()
    {
        // arrange
        var sut = new FakeSMTPEmailNotifier(failuresBeforeSuccess: 2);

        // act
        await sut.SendEmailAsync("customer@example.com", "noreply@pitstop.nl", "Reminder", "Body");

        // assert
        // Two failed attempts followed by one successful attempt.
        Assert.AreEqual(3, sut.Attempts);
    }

    [TestMethod]
    public async Task SendEmail_Should_Throw_When_All_Attempts_Fail()
    {
        // arrange
        var sut = new FakeSMTPEmailNotifier(failuresBeforeSuccess: int.MaxValue);

        // act
        await Assert.ThrowsAsync<SmtpException>(() =>
            sut.SendEmailAsync("customer@example.com", "noreply@pitstop.nl", "Reminder", "Body"));

        // assert
        // One initial attempt plus three retries.
        Assert.AreEqual(4, sut.Attempts);
    }

    /// <summary>
    /// Replaces the SMTP network call with a fake that fails a given number of times before it succeeds.
    /// </summary>
    private class FakeSMTPEmailNotifier : SMTPEmailNotifier
    {
        private readonly int _failuresBeforeSuccess;

        public int Attempts { get; private set; }
        public NetworkCredential LastCredentials { get; private set; }
        public string LastTo { get; private set; }
        public string LastFrom { get; private set; }
        public string LastSubject { get; private set; }

        public FakeSMTPEmailNotifier(int failuresBeforeSuccess)
            : base("smtp.test", 25, USER_NAME, PASSWORD, retryDelay: TimeSpan.Zero)
        {
            _failuresBeforeSuccess = failuresBeforeSuccess;
        }

        protected override Task SendMailAsync(MailMessage message, NetworkCredential credentials,
            CancellationToken cancellationToken)
        {
            Attempts++;
            LastCredentials = credentials;
            LastTo = message.To.ToString();
            LastFrom = message.From.Address;
            LastSubject = message.Subject;
            if (Attempts <= _failuresBeforeSuccess)
            {
                // Throw from an async Task (not synchronously), like SmtpClient.SendMailAsync does.
                return Task.FromException(new SmtpException("SMTP server unavailable"));
            }
            return Task.CompletedTask;
        }
    }
}
