# 3. System Scope and Context

## 3.1 Business Context

Pitstop is used by employees of the fictitious "PitStop" garage. There are no external system integrations besides a simulated print service (PrestoPrint) for invoices and a simulated email server (MailDev).

![Business Context](img/03-business-context.png)

*Diagram source: [diagrams/03-business-context.puml](diagrams/03-business-context.puml)*

| Actor / System     | Description |
|--------------------|-------------|
| **Garage Employee** | Uses the web application to manage customers, vehicles, and the workshop planning. |
| **MailDev**         | Simulated SMTP/POP3 server that captures all outbound emails (notifications and invoices). In production, this would be a real mail server. |
| **PrestoPrint**     | Fictitious external printing company. Invoices are emailed to them as HTML. Simulated via MailDev. |

## 3.2 Technical Context

![Technical Context](img/03-technical-context.png)

*Diagram source: [diagrams/03-technical-context.puml](diagrams/03-technical-context.puml)*

| Channel / Protocol | From → To | Description |
|--------------------|-----------|-------------|
| **HTTP/REST** | Browser → WebApp | User interaction via ASP.NET Core MVC frontend. All CSS and JavaScript is served by the WebApp itself (Vite bundles); there are no CDN dependencies. |
| **HTTP/REST** | WebApp → APIs | Typed HTTP clients (Refit) call Customer, Vehicle, and Workshop Management APIs. Errors come back as ProblemDetails ([ADR-0015](../ADRs/0015-problemdetails-as-api-error-contract.md)). Only GET requests are retried ([ADR-0016](../ADRs/0016-webapp-http-resilience.md)). No API gateway (see [ADR-0006](../ADRs/0006-no-api-gateway.md)). |
| **AMQP** | APIs / TimeService → RabbitMQ → Services | Domain events are published to RabbitMQ fanout exchanges and consumed by subscribing services. The APIs publish from a transactional outbox, not during the HTTP request ([ADR-0014](../ADRs/0014-transactional-outbox.md)). Messages that can't be processed go to a per-queue dead-letter queue `<queue>.dlq` ([ADR-0011](../ADRs/0011-dead-letter-failed-messages.md)). |
| **TCP (PostgreSQL wire protocol)** | APIs / Services → PostgreSQL | Each service uses its own database on a shared PostgreSQL server (not the AuditlogService and TimeService). |
| **File system** | AuditlogService → volume | The audit log is appended to a daily text file in `/var/log/pitstop/auditlog`, mounted on `.containerdata/auditlog` in Docker Compose. |
| **SMTP** | Notification/Invoice Service → MailDev | Emails are sent via SMTP to the MailDev test server. |
| **HTTP** | All services → Seq | Structured log events are sent to the Seq log server (Serilog sink). No message bodies with personal data are logged to Seq. |

---
[← Back to arc42 index](arc42.md)
