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

See the [release notes](RELEASE-NOTES.md) for recent changes and upgrade instructions.

![](pitstop-garage.png)

> This is an actual garage somewhere in Dresden Germany. Thanks to Thomas Moerkerken for the picture!
