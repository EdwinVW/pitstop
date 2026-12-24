# ADR-0019: System.Text.Json as the Only JSON Serializer

## Status
Accepted

## Date
2026-12-24

## Context
Pitstop used Newtonsoft.Json everywhere: in `MessageSerializer` of the Infrastructure.Messaging library (with `JObject` in its public API), in the event store of the WorkshopManagementAPI, in the three APIs (`AddNewtonsoftJson`) and in the WebApp's Refit clients (`Refit.Newtonsoft.Json`). System.Text.Json is part of .NET, is the default of ASP.NET Core and Refit, and is where Microsoft invests; Newtonsoft.Json is an extra dependency to keep up to date and scan.

Two properties of the code make the switch more than replacing calls:

- Commands and events are classes with **`public readonly` fields** and one constructor. Newtonsoft.Json includes public fields by default; System.Text.Json ignores them unless `IncludeFields` is set, and then serializes a message as `{}` and can't bind its constructor.
- Six message classes contain **ValueTuples** (`CustomerInfo`, `VehicleInfo`). Their element names don't exist at runtime, so both serializers write `Item1`, `Item2`, `Item3`.

Existing data (event store, outbox, queues, audit logs) doesn't have to be migrated: environments are rebuilt from scratch.

## Decision
- All JSON is (de)serialized with **System.Text.Json**. The packages `Newtonsoft.Json`, `Microsoft.AspNetCore.Mvc.NewtonsoftJson` and `Refit.Newtonsoft.Json` are removed.
- The message classes stay as they are (readonly fields, tuples). Every options instance sets **`IncludeFields = true`**.
- Messages and the event store keep their format: PascalCase property names (read case-insensitively), enums as camelCase text, ISO 8601 dates.
- `MessageSerializer.Deserialize(string)` returns a **`JsonNode`** instead of a `JObject`; `Deserialize<T>(JsonNode)` and `GetMessageId(JsonNode)` replace `ToObject<T>()` and the `MessageId` lookups. This breaking change is released as **Infrastructure.Messaging 8.0.0**.
- The HTTP options are configured per host (`AddJsonOptions` and `ConfigureHttpJsonOptions` in the APIs, `RestClientRegistration.CreateRefitSettings()` in the WebApp) with the ASP.NET Core web defaults. They don't live in the messaging library, which is about messaging only ([ADR-0009](0009-infrastructure-messaging-abstraction.md)).
- API responses keep their enum format: numeric, except `MaintenanceJobDTO.Status`, which is text.

## Rationale
- One serializer, from the platform, with no extra package to update and scan.
- Keeping the message classes, the property names and the tuples makes this a serializer swap without a contract change: the JSON on the bus and in the event store stays the same, so the audit log and dead-letter queues look as before.
- `JsonNode` is the closest counterpart of `JObject` (indexer, mutable) and is re-serialized exactly as stored, which the outbox relies on.

## Consequences

### Positive
- No Newtonsoft.Json in the solution, not even transitively.
- The tests serialize messages with `MessageSerializer` itself instead of a second serializer.
- The outbox republishes the stored JSON byte for byte (`JsonNode` keeps values as strings, where `JObject` parsed and re-formatted dates).

### Negative
- `IncludeFields = true` is easy to forget in a new options instance; the symptom is `{}` on the wire or a deserialization error. The conventions are documented in [section 8.1](../arc42/08-cross-cutting-concepts.md#json-serialization).
- System.Text.Json serializes by declared type, so code that serializes a base type must pass the runtime type.
- Refit's System.Text.Json serializer needs an explicit `TypeInfoResolver` (`DefaultJsonTypeInfoResolver`), because Refit never builds type metadata by reflection itself.
- The tuples stay a poor contract (`Item1..3`).
- Consumers of the messaging library must move to 8.0.0 (`JsonNode` instead of `JObject`).

## Alternatives Considered
- **Keep Newtonsoft.Json.** Works, but keeps a second serializer and three extra packages next to the platform default. Rejected.
- **Convert the message fields to properties.** Idiomatic for System.Text.Json and no `IncludeFields` needed, but a large mechanical change across all services and tests. Rejected for now.
- **Replace the tuples with records.** Self-describing JSON, but a contract change in six projects; better done as a separate change. Rejected for now.
- **camelCase for messages, aligned with the APIs.** More consistent, but changes the message format for no functional gain. Rejected.
- **`JsonElement` or a string-based API instead of `JsonNode`.** `JsonElement` has clumsier lookups; a string-based API would need a "publish pre-serialized JSON" path in the publisher. Rejected.
- **A source-generated `JsonSerializerContext` for Refit.** Trim- and AOT-safe, but every request and response type must be listed, and the WebApp isn't trimmed. Rejected.
