# 10. Quality Requirements

## 10.1 Quality Tree

![Quality Tree](img/10-quality-tree.png)

*Diagram source: [diagrams/10-quality-tree.puml](diagrams/10-quality-tree.puml)*

## 10.2 Quality Scenarios

### Learnability

| ID | Scenario | Measure |
|----|----------|---------|
| L1 | A .NET developer clones the repository and wants to understand the microservices architecture. | The developer can understand the overall architecture and the role of each service within 30 minutes by reading the documentation and browsing the code. |
| L2 | A conference attendee watches a demo and wants to see event-driven communication in action. | The presenter can register a customer and show the event flowing to consuming services via the Seq log server in real-time. |
| L3 | A developer wants to understand how event sourcing works. | The WorkshopManagementAPI provides a clear, isolated implementation of event sourcing with DDD aggregates that can be studied independently. |

### Operability

| ID | Scenario | Measure |
|----|----------|---------|
| O1 | A developer wants to run the entire system locally. | Running `docker compose up` starts all services and infrastructure. The system is accessible at `http://localhost:7005` within 2 minutes. |
| O2 | A developer wants to deploy the system on Kubernetes. | Kubernetes manifests in the `src/k8s/` folder can be applied to a cluster. The system starts successfully with service mesh (Istio or Linkerd) as an optional add-on. |
| O3 | An operator wants to inspect the health of a running service. | Every API service and the WebApp expose a `/hc` endpoint returning health status, including database connectivity for the APIs. Docker performs health checks every 30 seconds. |
| O4 | An operator wants to know which messages failed. | Every failed message is in a `<queue>.dlq` queue, visible in the RabbitMQ management UI, and can be moved back to its queue for replay. |

### Reliability

| ID | Scenario | Measure |
|----|----------|---------|
| R1 | PostgreSQL is slow to start during `docker compose up` (the first start initializes the data folder). | Docker Compose starts the services only once PostgreSQL reports healthy (`condition: service_healthy`). In addition, services retry database initialization at startup (Polly, 5–10 retries with a constant delay). After PostgreSQL is ready, services connect successfully without manual intervention. |
| R2 | RabbitMQ is temporarily unavailable. | Services retry the broker connection up to 9 times, 5 s apart. API requests keep succeeding without waiting for the broker; their events wait in the transactional outbox and are published, in order, within the 5 s polling interval after RabbitMQ is back ([ADR-0014](../ADRs/0014-transactional-outbox.md)). No event is lost. |
| R3 | The Customer Management API is offline when a maintenance job is being planned. | The Workshop Management bounded context operates autonomously using its local read-model (cached customer and vehicle data). |
| R4 | The WebApp cannot reach a backend API. | GET requests are retried 3 times with exponential backoff; then the WebApp shows the module's offline page. A POST is sent once and never duplicated. There is no circuit breaker. |
| R5 | PostgreSQL is down while a consumer processes an event. | The message is dead-lettered, not lost. After PostgreSQL is back, replaying the message from the `.dlq` produces the same result as if it had been processed the first time. |
| R6 | The same event is delivered twice (redelivery or replay). | No duplicate rows, no error, and the read model keeps processing subsequent events. |
| R7 | The mail server is down during the daily invoice run. | Invoices are stored but not marked as sent; they are sent on the next `DayHasPassed`. No invoice is created twice for the same jobs. |
| R8 | One customer record is missing during the daily invoice or notification run. | That customer is logged and skipped; all other customers still get their invoice or reminder. |
| R9 | A user submits the "plan maintenance job" form twice. | Only one job is planned; the second submit is rejected with a clear message (409). |

---
[← Back to arc42 index](arc42.md)
