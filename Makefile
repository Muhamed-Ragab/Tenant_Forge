DASHBOARD_DIR := src/TenantForge.Dashboard
SLN := TenantForge.slnx

.DEFAULT_GOAL := help

.PHONY: help \
	restore build test format clean \
	run-api run-worker dev-api dev-worker \
	dashboard-install dashboard-dev dashboard-build dashboard-preview dashboard-gen-api \
	infra-up infra-ps infra-down infra-logs \
	build-all dev

help: ## Show available targets
	@grep -E '^[a-zA-Z0-9_-]+:.*?## ' $(MAKEFILE_LIST) | awk 'BEGIN {FS = ":.*?## "}; {printf "  \033[36m%-20s\033[0m %s\n", $$1, $$2}'

# --- .NET ---

restore: ## Restore .NET dependencies using lock file
	dotnet restore $(SLN) --use-lock-file

build: ## Build .NET solution (no restore)
	dotnet build $(SLN) --no-restore

test: ## Run .NET tests (no build)
	dotnet test $(SLN) --no-build

format: ## Format .NET code and verify analyzers
	dotnet format $(SLN)

clean: ## Clean .NET build artifacts
	dotnet clean $(SLN)

run-api: ## Run TenantForge.Api
	dotnet run --project src/TenantForge.Api

run-worker: ## Run TenantForge.Worker
	dotnet run --project src/TenantForge.Worker

dev-api: ## Run TenantForge.Api with hot reload (dotnet watch)
	dotnet watch --project src/TenantForge.Api

dev-worker: ## Run TenantForge.Worker with hot reload (dotnet watch)
	dotnet watch --project src/TenantForge.Worker

# --- Dashboard (pnpm) ---

dashboard-install: ## Install dashboard dependencies with pnpm
	pnpm --dir $(DASHBOARD_DIR) install

dashboard-dev: ## Start dashboard Vite dev server
	pnpm --dir $(DASHBOARD_DIR) run dev

dashboard-build: ## Type-check and build dashboard for production
	pnpm --dir $(DASHBOARD_DIR) run build

dashboard-preview: ## Preview production dashboard build
	pnpm --dir $(DASHBOARD_DIR) run preview

dashboard-gen-api: ## Regenerate dashboard OpenAPI TypeScript types from running API
	pnpm --dir $(DASHBOARD_DIR) run gen:api

# --- Docker Infrastructure ---

infra-up: ## Start local Postgres, Toxiproxy, and OTEL viewer containers
	docker compose up -d

infra-ps: ## Show status of local infrastructure containers
	docker compose ps

infra-down: ## Stop and remove local infrastructure containers and volumes
	docker compose down -v

infra-logs: ## Tail logs from local infrastructure containers
	docker compose logs -f

# --- Combined ---

build-all: build dashboard-build ## Build both .NET solution and dashboard

dev: ## Start API, Worker (watch), and Dashboard dev servers concurrently
	"$(MAKE)" -j3 dev-api dev-worker dashboard-dev
