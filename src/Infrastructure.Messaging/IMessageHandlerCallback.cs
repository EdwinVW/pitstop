namespace Pitstop.Infrastructure.Messaging;

public interface IMessageHandlerCallback
{
    /// <summary>
    /// Handle a received message.
    /// </summary>
    /// <returns>
    /// True when the message was handled (it is acknowledged). False when it could not be handled:
    /// the message is then moved to the dead-letter queue. Throwing an exception has the same effect as false.
    /// </returns>
    Task<bool> HandleMessageAsync(string messageType, string message);
}