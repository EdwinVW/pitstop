# Pitstop.Infrastructure.Messaging library
This library contains helper-classes for working with messaging within the Pitstop sample solution. It contains the following items:

- The base-classes for Commands and Events.
- Interfaces that abstract functionality to publish and consume messages using a message-broker. 
- Implementations for the interfaces that use RabbitMQ as message-broker.
- A helper class (_MessageSerializer_) for serializing and deserializing commands and events to and from JSON.
- A transactional outbox dispatcher (namespace `Pitstop.Infrastructure.Messaging.Outbox`).

## Handling failed messages

The message-handler settles every message it receives:

- The callback returns `true`: the message is acknowledged and removed from the queue.
- The callback returns `false`, throws an exception, or the message has no `MessageType` header: the message is rejected without requeue. RabbitMQ moves it to the dead-letter queue `<queue>.dlq` (via the dead-letter exchange `<queue>.dlx`). The handler declares both itself.

Messages in a dead-letter queue stay there until someone looks at them. To replay one, move it back to the original queue, for example with the *Move messages* option of the RabbitMQ management UI (requires the shovel plugin).

The optional `PrefetchCount` setting in the `RabbitMQHandler` config-section limits the number of unacknowledged messages the broker delivers to the handler at a time (default: 10).

## Transactional outbox

Saving data and then publishing an event is a dual write: when the publish fails, the data is stored but the event is lost. With the outbox, the application stores the event in its own database, in the same transaction as the data. The `OutboxDispatcher` publishes it afterwards.

To use it:

1. Implement `IOutboxStore` on your database: `GetPendingAsync` returns the unpublished messages in publish order, `MarkPublishedAsync` marks one as published (or deletes it).
2. Register a publisher and the outbox:
   ```csharp
   builder.Services.UseRabbitMQMessagePublisher(builder.Configuration);
   builder.Services.AddOutbox(sp => new MyOutboxStore(sp.GetRequiredService<MyDbContext>()));
   ```
3. Store the event with the data, and call `IOutboxSignal.Notify()` after the commit.

Things to know:

- The dispatcher runs a cycle right after a signal, and otherwise every polling interval (default 5 seconds; the optional `pollingInterval` parameter of `AddOutbox`). The interval picks up messages whose signal was missed, e.g. after a restart or a broker outage.
- The store is resolved in its own DI scope per cycle, so it can depend on scoped services such as an EF `DbContext`.
- A cycle stops at the first message that fails to publish, so a later message is never published before an earlier one. The rest is retried in the next cycle.
- Delivery is **at-least-once**. A crash between the publish and `MarkPublishedAsync`, or two instances of the application on one database, can publish a message twice. Consumers must be idempotent.

## Release notes

### Version 8.0.0
- [**Breaking**] `MessageSerializer` uses `System.Text.Json` instead of Newtonsoft.Json. The library no longer depends on Newtonsoft.Json.
- [**Breaking**] `MessageSerializer.Deserialize(string)` returns a `System.Text.Json.Nodes.JsonNode` instead of a `JObject`. Use `MessageSerializer.Deserialize<T>(JsonNode)` instead of `JObject.ToObject<T>()`, so the message is deserialized with the serializer's options.
- Add `MessageSerializer.Deserialize<T>(string)` to deserialize JSON directly to a message.
- Add `MessageSerializer.GetMessageId(JsonNode)` to read the `MessageId` of a message (e.g. for logging).
- The JSON format stays the same: public (readonly) fields are included, property names are PascalCase, enums are camelCase text and dates are ISO 8601. Property names are read case-insensitively.
- **Migration:** consumers on 7.x and producers on 8.0 (or the other way around) can exchange messages, but update all services together to keep one serializer in the solution.

### Version 7.0.0
- [**Breaking**] Failed messages are dead-lettered. The message-handler nacks (without requeue) a message when the callback returns `false` or throws, or when the `MessageType` header is missing. Before, such a message was never acknowledged and stayed unacked until the channel closed.
- [**Breaking**] The handler declares a dead-letter exchange (`<queue>.dlx`) and dead-letter queue (`<queue>.dlq`) and declares the queue with the `x-dead-letter-exchange` argument. **Migration:** RabbitMQ refuses to redeclare an existing queue with different arguments (`PRECONDITION_FAILED`), so delete the existing queues of all consumers once before starting this version (management UI or `rabbitmqadmin delete queue name=<queue>`). Messages still in those queues are lost.
- [**Breaking**] `UseRabbitMQMessageHandler` and `UseRabbitMQMessagePublisher` register a singleton instead of a transient instance. The publisher keeps one connection open for the lifetime of the application.
- [**Breaking**] `RabbitMQMessagePublisher` implements `IAsyncDisposable` and no longer has a finalizer. Dispose it (the DI container does this) to close the connection.
- Add the optional `PrefetchCount` setting (default 10), applied with `BasicQos`.
- Each registration keeps its own settings, so one application can register both a handler and a publisher with different settings.
- Add `Configuration.ReadSettings`, which returns the parsed settings as a `RabbitMQSettings` record.
- Concurrent publishes on one publisher are serialized, so the publisher is safe to use from multiple threads.
- Add a transactional outbox: `IOutboxStore`, `IOutboxSignal`, `OutboxDispatcher` and `AddOutbox` (see *Transactional outbox*). No new package dependencies.

### Version 6.0.0
- [**Breaking**] Make RabbitMQ MessageHandler and MessagePublisher Start and Stop methods asynchronous and handle exceptions properly.

### Version 5.7.0
- Target .NET 11.
- Upgrade all NuGet references to the latest version.

### Version 5.6.0
- Upgrade all NuGet references to the latest version.

### Version 5.5.0
- Upgrade all NuGet references to the latest version.

### Version 5.4.0
- Upgrade all NuGet references to the latest version.

### Version 5.3.0
- Target .NET 10.

### Version 5.2.0
- Target .NET 9.
- Fix breaking changes in RabbitMQ Client 7.x (thanks to eNeRGy164 (Michaël Hompus)).
- Upgrade all NuGet references to the latest version.

### Version 5.1.0
- Add ability to specify a virtual host for RabbitMQ.
- Upgrade all NuGet references to the latest version.

### Version 5.0.0
- Target .NET 8
- Upgrade all NuGet references to the latest version.

### Version 4.0.0
- Target .NET 7
- Upgrade all NuGet references to the latest version.

### Version 3.0.1
- Upgrade all NuGet references to the latest version.

### Version 3.0.0
- Target .NET 5.0
- Upgrade all NuGet references to the latest version.

### Version 2.7.1
- Upgrade all NuGet references to the latest version.

### Version 2.7.0
- Add support for specifying the RabbitMQ port.

### Version 2.6.0
- Add configuration support for easier DI registration.

### Version 2.5.0
- Refactor RabbitMQMessagePublisher so it keeps the connection to RabbitMQ open (in stead of recreating it with every publish action).

### Version 2.4.0
- Upgrade all dependencies to the latest version.
 
### Version 2.3.0
- Add overload for connecting to RabbitMQ clusters.

### Version 2.2.0
- Upgrade project to target netstandard2.1.
- Upgrade all dependencies to the latest version.

### Version 2.1.0
- Upgrade all dependencies to the latest version.

### Version 2.0.0
- [**Breaking**] Remove the use of the _MessageTypes_ enum that contained all the available message-types. Throughout the solution, message-type is now a simple string.
- [**Breaking**] Remove the _MessageTypes_ enum from all the interfaces and implementations.
- [**Breaking**] Remove the _MessageTypes_ enum.
- [**Breaking**] Remove the _MessageType_ parameter from the Message base-class constructor. 
- Add some additional convenience-constructors to the _Message_, _Command_ and _Event_ classes that enable a developer to use them without explicitly specifying the _MessageId_ and _MessageType_ parameters. If omitted, _MessageId_ is automatically filled with a new Guid and _MessageType_ is automatically filled with name of the class.

### Version 1.1.0
- Upgrade to .NET Core 2.2.
- Upgrade all dependencies to the latest version.

### Version 1.0.0
Initial version. 