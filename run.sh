#!/usr/bin/env bash

PIDS_FILE=".dev-pids"

kill_process() {
  local pid=$1
  if [ -n "$pid" ]; then
    # Check if we are running in Windows (MSYS/Git Bash/Cygwin)
    if [[ "$OSTYPE" == "msys" || "$OSTYPE" == "cygwin" || "$OSTYPE" == "win32" ]]; then
      # Use taskkill with force (/F) and tree (/T) to kill child processes
      taskkill //F //T //PID "$pid" >/dev/null 2>&1 || kill -9 "$pid" >/dev/null 2>&1
    else
      kill -15 "$pid" >/dev/null 2>&1 || kill -9 "$pid" >/dev/null 2>&1
    fi
  fi
}

stop_env() {
  echo -e "\033[33mStopping CagDemo environment...\033[0m"
  if [ -f "$PIDS_FILE" ]; then
    while read -r pid; do
      if [ -n "$pid" ]; then
        echo "Stopping process tree for PID $pid..."
        kill_process "$pid"
      fi
    done < "$PIDS_FILE"
    rm -f "$PIDS_FILE"
  else
    echo "No active process PIDs file found."
  fi

  echo -e "\033[33mStopping Docker containers...\033[0m"
  docker compose -f backend/docker-compose.yml down

  echo -e "\033[32mEnvironment stopped successfully!\033[0m"
}

start_env() {
  if [ -f "$PIDS_FILE" ]; then
    echo -e "\033[31mWarning: A dev environment seems to be already running. Run './run.sh stop' first.\033[0m"
    exit 1
  fi

  echo -e "\033[36mStarting Docker containers (Redis + Aspire Dashboard)...\033[0m"
  docker compose -f backend/docker-compose.yml up -d
  if [ $? -ne 0 ]; then
    echo -e "\033[31mError: Failed to start Docker containers.\033[0m"
    exit 1
  fi

  echo -e "\033[36mStarting Backend API in the background...\033[0m"
  (cd backend && dotnet run --project src/CagDemo.Api/CagDemo.csproj --launch-profile http > ../.backend.log 2>&1 < /dev/null) &
  backend_pid=$!

  echo -e "\033[36mStarting Frontend UI in the background...\033[0m"
  (cd ui && npm run dev > ../.frontend.log 2>&1 < /dev/null) &
  frontend_pid=$!

  echo "$backend_pid" > "$PIDS_FILE"
  echo "$frontend_pid" >> "$PIDS_FILE"

  echo -e "\033[32mEnvironment started successfully!\033[0m"
  echo " - Backend API PID: $backend_pid (logs: .backend.log)"
  echo " - Frontend UI PID: $frontend_pid (logs: .frontend.log)"
  echo -e "\033[33mTo stop everything, run: ./run.sh stop\033[0m"
}

case "$1" in
  stop)
    stop_env
    ;;
  *)
    start_env
    ;;
esac
