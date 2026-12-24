# Pitstop - Garage Management System

This repo contains a sample application based on a Garage Management System for Pitstop - a fictitious garage / car repair shop. The primary goal of this sample is to demonstrate several software-architecture concepts like:
  
* Microservices  
* CQRS  
* Event driven Architecture (publish/subscribe via a message broker)  
* Event sourcing  
* Domain Driven Design (DDD)  
* Eventual Consistency  
* Reliable messaging (transactional outbox, at-least-once delivery, idempotent consumers, dead-lettering)  

how to build services that are robust and observable:

* Resilience (retries for transient failures, health checks)
* Centralized, structured logging
* Consistent API error handling (ProblemDetails)

how to use container-technologies like:

* Docker (and Docker Compose)
* Kubernetes (plain manifests and Helm)
* Istio (service-mesh)
* Linkerd (service-mesh)
* Service-mesh scenarios like canary releases, traffic mirroring and fault injection

and how to implement automated tests:

* Unit tests (domain logic, APIs, message handlers and the messaging infrastructure)
* Automated UI tests

See [the Wiki for this repository](https://github.com/EdwinVW/pitstop/wiki "Pitstop Wiki") for more information about the solution and instructions on how to build, run and test the application using Docker-compose and Kubernetes. 

Also see the [Arc42 architecture documentation](docs/arc42/arc42.md) in the `docs` folder for more information on the application's architecture.

## Credentials (demo only)

To keep the sample easy to run, all credentials are committed in plain text. **Do not reuse them outside a local demo environment.** They live in:

* `src/*/appsettings.Development.json` and `src/*/appsettings.Production.json` — the RabbitMQ user, the SQL Server connection strings and the SMTP user
* `src/docker-compose.yml` — the SQL Server `sa` password
* `src/rabbitmq/rabbitmq.conf` — the RabbitMQ default user
* `src/k8s/sqlserver*.yaml` and `src/k8s/rabbitmq.yaml` — the same SQL Server and RabbitMQ credentials for Kubernetes

All services connect to SQL Server with the `sa` account.

A real deployment would instead:

* keep secrets out of source control: pass them as environment variables (for example from a `.env` file that is not committed) and use Kubernetes Secrets (or a vault) instead of plain values in the manifests
* give every service its own SQL login with access to its own database only, instead of sharing `sa`
* use `dotnet user-secrets` for local development

![](pitstop-garage.png)

> This is an actual garage somewhere in Dresden Germany. Thanks to Thomas Moerkerken for the picture!
