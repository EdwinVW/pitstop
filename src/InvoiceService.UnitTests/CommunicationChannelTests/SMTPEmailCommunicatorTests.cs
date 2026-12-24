using System.Net;

namespace Pitstop.InvoiceService.UnitTests.CommunicationChannelTests;

[TestClass]
public class SMTPEmailCommunicatorTests
{
    private const string USER_NAME = "invoice-user";
    private const string PASSWORD = "invoice-password";

    [TestMethod]
    public async Task SendEmail_Should_Use_The_Configured_Credentials()
    {
        // arrange
        var sut = new FakeSMTPEmailCommunicator(failuresBeforeSuccess: 0);

        // act
        await sut.SendEmailAsync(CreateMessage());

        // assert
        Assert.AreEqual(1, sut.Attempts);
        Assert.AreEqual(USER_NAME, sut.LastCredentials.UserName);
        Assert.AreEqual(PASSWORD, sut.LastCredentials.Password);
    }

    [TestMethod]
    public async Task SendEmail_Should_Retry_When_Sending_Fails_Transiently()
    {
        // arrange
        var sut = new FakeSMTPEmailCommunicator(failuresBeforeSuccess: 2);

        // act
        await sut.SendEmailAsync(CreateMessage());

        // assert
        // Two failed attempts followed by one successful attempt.
        Assert.AreEqual(3, sut.Attempts);
    }

    [TestMethod]
    public async Task SendEmail_Should_Throw_When_All_Attempts_Fail()
    {
        // arrange
        var sut = new FakeSMTPEmailCommunicator(failuresBeforeSuccess: int.MaxValue);

        // act
        await Assert.ThrowsAsync<SmtpException>(() => sut.SendEmailAsync(CreateMessage()));

        // assert
        // One initial attempt plus three retries.
        Assert.AreEqual(4, sut.Attempts);
    }

    [TestMethod]
    public async Task SendEmail_Should_Not_Retry_Non_Smtp_Errors()
    {
        // arrange
        var sut = new FakeSMTPEmailCommunicator(failuresBeforeSuccess: int.MaxValue,
            failure: new InvalidOperationException("Invalid message"));

        // act
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.SendEmailAsync(CreateMessage()));

        // assert
        Assert.AreEqual(1, sut.Attempts);
    }

    private static MailMessage CreateMessage()
    {
        return new MailMessage("invoicing@pitstop.nl", "printing@pitstop.nl", "Invoice", "<html></html>");
    }

    /// <summary>
    /// Replaces the SMTP network call with a fake that fails a given number of times before it succeeds.
    /// </summary>
    private class FakeSMTPEmailCommunicator : SMTPEmailCommunicator
    {
        private readonly int _failuresBeforeSuccess;
        private readonly Exception _failure;

        public int Attempts { get; private set; }
        public NetworkCredential LastCredentials { get; private set; }

        public FakeSMTPEmailCommunicator(int failuresBeforeSuccess, Exception failure = null)
            : base("smtp.test", 25, USER_NAME, PASSWORD, retryDelay: TimeSpan.Zero)
        {
            _failuresBeforeSuccess = failuresBeforeSuccess;
            _failure = failure ?? new SmtpException("SMTP server unavailable");
        }

        protected override Task SendMailAsync(MailMessage message, NetworkCredential credentials,
            CancellationToken cancellationToken)
        {
            Attempts++;
            LastCredentials = credentials;
            if (Attempts <= _failuresBeforeSuccess)
            {
                // Throw from an async Task (not synchronously), like SmtpClient.SendMailAsync does.
                return Task.FromException(_failure);
            }
            return Task.CompletedTask;
        }
    }
}
