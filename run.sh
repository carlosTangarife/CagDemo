#!/usr/bin/env bash
#
# CagDemo local environment lifecycle manager.
#   ./run.sh start     Start Docker (Redis + Aspire), backend API, frontend UI
#   ./run.sh stop      Stop everything started by this script
#   ./run.sh restart   stop + start
#   ./run.sh status    Show what's running
#
set -uo pipefail

PIDS_FILE=".dev-pids"
BACKEND_PORT=5000
FRONTEND_PORT=3000
BACKEND_URL="http://localhost:${BACKEND_PORT}"
FRONTEND_URL="http://localhost:${FRONTEND_PORT}"

c_info()  { echo -e "\033[36m$*\033[0m"; }
c_ok()    { echo -e "\033[32m$*\033[0m"; }
c_warn()  { echo -e "\033[33m$*\033[0m"; }
c_err()   { echo -e "\033[31m$*\033[0m"; }

is_windows() {
  [[ "$OSTYPE" == "msys" || "$OSTYPE" == "cygwin" || "$OSTYPE" == "win32" ]]
}

require_cmd() {
  if ! command -v "$1" >/dev/null 2>&1; then
    c_err "Error: required command '$1' not found in PATH."
    exit 1
  fi
}

# Kill a process and its children (cross-platform).
kill_process() {
  local pid=$1
  [ -z "$pid" ] && return 0
  if is_windows; then
    taskkill //F //T //PID "$pid" >/dev/null 2>&1 || kill -9 "$pid" >/dev/null 2>&1
  else
    kill -15 "$pid" >/dev/null 2>&1 || kill -9 "$pid" >/dev/null 2>&1
  fi
}

# Reliable cleanup: kill whatever is LISTENING on a TCP port.
# PID-tree kill alone is flaky in Git Bash (bash subshell PID != node/dotnet winpid).
free_port() {
  local port=$1 pids pid
  if is_windows; then
    pids=$(netstat -ano 2>/dev/null | grep -E "LISTENING" | grep -E ":${port}\b" | awk '{print $NF}' | sort -u)
    for pid in $pids; do
      [ -n "$pid" ] && [ "$pid" != "0" ] && taskkill //F //T //PID "$pid" >/dev/null 2>&1
    done
  else
    pids=$(lsof -ti tcp:"$port" 2>/dev/null)
    for pid in $pids; do
      [ -n "$pid" ] && kill -9 "$pid" >/dev/null 2>&1
    done
  fi
}

# Poll an HTTP endpoint until it responds (any status = process is up).
wait_for_http() {
  local url=$1 name=$2 tries=${3:-60} i
  for ((i = 1; i <= tries; i++)); do
    if curl -s -o /dev/null -m 2 "$url"; then
      c_ok "  $name is up (${url})"
      return 0
    fi
    sleep 1
  done
  c_warn "  WARNING: $name did not respond at $url after ${tries}s — check its log."
  return 1
}

ensure_ui_deps() {
  if [ ! -d "ui/node_modules" ] || [ ! -d "ui/node_modules/react-markdown" ]; then
    c_info "Installing frontend dependencies (ui/node_modules missing or incomplete)..."
    (cd ui && npm install) || { c_err "npm install failed."; exit 1; }
  fi
}

stop_env() {
  c_warn "Stopping CagDemo environment..."

  if [ -f "$PIDS_FILE" ]; then
    while read -r pid; do
      [ -n "$pid" ] && { echo "Stopping process tree for PID $pid..."; kill_process "$pid"; }
    done < "$PIDS_FILE"
    rm -f "$PIDS_FILE"
  else
    echo "No PID file found — falling back to port-based cleanup."
  fi

  # Always free the known ports to catch orphans left by crashes or flaky PID kills.
  free_port "$BACKEND_PORT"
  free_port "$FRONTEND_PORT"

  c_warn "Stopping Docker containers..."
  docker compose -f backend/docker-compose.yml down

  c_ok "Environment stopped successfully!"
}

start_env() {
  if [ -f "$PIDS_FILE" ]; then
    c_err "Warning: a dev environment seems to be already running. Run './run.sh stop' first."
    exit 1
  fi

  require_cmd docker
  require_cmd dotnet
  require_cmd npm
  require_cmd curl

  # Clear orphaned listeners from a previous crashed run.
  free_port "$BACKEND_PORT"
  free_port "$FRONTEND_PORT"

  c_info "Starting Docker containers (Redis + Aspire Dashboard)..."
  if ! docker compose -f backend/docker-compose.yml up -d; then
    c_err "Error: Failed to start Docker containers."
    exit 1
  fi

  ensure_ui_deps

  # Clear stale Turbopack/Next cache. A stale .next is what surfaces as
  # "Cannot find module 'react-markdown'" after dependency changes.
  c_info "Clearing frontend build cache (ui/.next)..."
  rm -rf ui/.next 2>/dev/null || true

  c_info "Starting Backend API in the background..."
  (cd backend && dotnet run --project src/CagDemo.Api/CagDemo.csproj --launch-profile http > ../.backend.log 2>&1 < /dev/null) &
  backend_pid=$!

  c_info "Starting Frontend UI in the background..."
  (cd ui && npm run dev > ../.frontend.log 2>&1 < /dev/null) &
  frontend_pid=$!

  echo "$backend_pid" > "$PIDS_FILE"
  echo "$frontend_pid" >> "$PIDS_FILE"

  c_info "Waiting for services to become ready..."
  wait_for_http "$BACKEND_URL"  "Backend API" 90
  wait_for_http "$FRONTEND_URL" "Frontend UI" 60

  c_ok "Environment started!"
  echo " - Backend API:  $BACKEND_URL        (PID $backend_pid, logs: .backend.log)"
  echo " - Frontend UI:  $FRONTEND_URL        (PID $frontend_pid, logs: .frontend.log)"
  c_warn "To stop everything, run: ./run.sh stop"
}

status_env() {
  c_info "CagDemo environment status:"
  if curl -s -o /dev/null -m 2 "$BACKEND_URL"; then c_ok "  Backend API : UP   ($BACKEND_URL)"; else c_err "  Backend API : DOWN ($BACKEND_URL)"; fi
  if curl -s -o /dev/null -m 2 "$FRONTEND_URL"; then c_ok "  Frontend UI : UP   ($FRONTEND_URL)"; else c_err "  Frontend UI : DOWN ($FRONTEND_URL)"; fi
  echo "  Docker:"
  docker compose -f backend/docker-compose.yml ps 2>/dev/null | sed 's/^/    /'
}

# True only when BOTH services answer — a half-up stack is treated as not-up.
stack_is_up() {
  curl -s -o /dev/null -m 2 "$BACKEND_URL" && curl -s -o /dev/null -m 2 "$FRONTEND_URL"
}

ensure_e2e_deps() {
  if [ ! -d "e2e/node_modules" ]; then
    c_info "Installing E2E dependencies (e2e/node_modules missing)..."
    (cd e2e && npm install) || { c_err "npm install (e2e) failed."; exit 1; }
  fi
  # Idempotent — fast no-op when Chromium is already installed.
  c_info "Ensuring Playwright Chromium is installed..."
  (cd e2e && npx playwright install chromium) || { c_err "Playwright browser install failed."; exit 1; }
}

# Run the Playwright E2E suite. Starts the stack only if it isn't already up,
# and tears down ONLY what it started (a pre-existing dev stack is left running).
#   ./run.sh test                 matrix + smoke
#   ./run.sh test --mocked-only   matrix only (skips @smoke; no provider needed)
test_env() {
  local mocked_only=0 arg
  for arg in "$@"; do
    case "$arg" in
      --mocked-only) mocked_only=1 ;;
      *) c_warn "Unknown option for 'test': $arg" ;;
    esac
  done

  require_cmd npm
  require_cmd npx
  require_cmd curl

  local started_here=0
  if stack_is_up; then
    c_info "Reusing the already-running stack."
  else
    c_info "Stack not fully up — starting it for the test run..."
    [ -f "$PIDS_FILE" ] && stop_env   # clear stale state so start_env doesn't bail
    started_here=1
    start_env
  fi

  ensure_e2e_deps

  local rc=0
  if [ "$mocked_only" = "1" ]; then
    c_info "Running Playwright (matrix only — smoke skipped)..."
    (cd e2e && E2E_MOCKED_ONLY=1 npx playwright test) || rc=$?
  else
    c_info "Running Playwright (matrix + smoke)..."
    (cd e2e && npx playwright test) || rc=$?
  fi

  if [ "$started_here" = "1" ]; then
    c_info "Tearing down the stack started for this test run..."
    stop_env
  else
    c_info "Leaving the pre-existing stack running."
  fi

  if [ "$rc" -eq 0 ]; then
    c_ok "E2E suite passed."
  else
    c_err "E2E suite failed (exit ${rc})."
  fi
  return "$rc"
}

case "${1:-start}" in
  stop)    stop_env ;;
  restart) stop_env; echo; start_env ;;
  status)  status_env ;;
  test)    shift; test_env "$@"; exit $? ;;
  start|*) start_env ;;
esac
