FROM pitstop-dotnet-sdk-base:1.0 AS build-env
WORKDIR /app

# Install node and pnpm
ENV NODE_VERSION=26.x
ENV PNPM_VERSION=12
RUN apt-get -y update \
    && apt-get install -y curl \
    && curl -sL https://deb.nodesource.com/setup_${NODE_VERSION} | sh - \
    && apt-get install -y nodejs \
    && apt-get clean \
    && npm install -g pnpm@${PNPM_VERSION}

# Copy necessary files and restore as distinct layer
COPY *.csproj ./
RUN dotnet restore

# Copy everything else and build
COPY . ./
# Front-end: install exactly what pnpm-lock.yaml specifies, fail on high/critical vulnerabilities, then bundle with Vite.
RUN pnpm install --frozen-lockfile
RUN pnpm audit --audit-level high
RUN pnpm run build
RUN dotnet publish -c Release -o out

# Build runtime image
FROM pitstop-dotnet-aspnet-base:1.0
WORKDIR /app
COPY --from=build-env /app/out .

# Expose ports
EXPOSE 7005/tcp
ENV ASPNETCORE_URLS=http://*:7005
HEALTHCHECK --interval=30s --timeout=3s --retries=1 CMD curl --silent --fail http://localhost:7005/hc || exit 1

# Start
ENTRYPOINT ["dotnet", "Pitstop.WebApp.dll"]
