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

### Running the tests

Run the unit tests with the script in `src/scripts` (works from any folder; extra arguments go to `dotnet test`):

```
./src/scripts/RunUnitTests.sh      # or RunUnitTests.ps1 in PowerShell
```

Or run them directly from the `src` folder:

```
dotnet test pitstop.sln --filter "TestCategory!=UI"
```

The filter skips the UI tests (`src/UITest`, test category `UI`). Run those only on purpose: they need the complete system running (Docker Compose or Kubernetes), and **they empty all Pitstop databases before each test**, so they wipe any demo data. The UI tests drive Microsoft Edge. Run them in one of two ways:

- From the `src/UITest` folder. This runs only the UITest project, so no filter is needed:

  ```
  dotnet test
  ```

- From the `src` folder, through the solution:

  ```
  dotnet test pitstop.sln --filter "TestCategory=UI"
  ```

If Edge is not installed, install it with Playwright after a build (from the `src/UITest` folder): `pwsh bin/Debug/net11.0/playwright.ps1 install msedge`.

See [the Wiki for this repository](https://github.com/EdwinVW/pitstop/wiki "Pitstop Wiki") for more information about the solution and instructions on how to build, run and test the application using Docker-compose and Kubernetes. 

Also see the [Arc42 architecture documentation](docs/arc42/arc42.md) in the `docs` folder for more information on the application's architecture.

See the [release notes](RELEASE-NOTES.md) for recent changes and upgrade instructions.

![](pitstop-garage.png)

> This is an actual garage somewhere in Dresden Germany. Thanks to Thomas Moerkerken for the picture!
