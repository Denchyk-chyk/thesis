#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BACKEND_PROJECT="$ROOT_DIR/Backend/BDFleVi/BDFleVi/BDFleVi.csproj"
FRONTEND_DIR="$ROOT_DIR/Frontend"

echo "Starting BDFleVi development environment..."
echo "MongoDB must already be running on mongodb://127.0.0.1:27017."

dotnet run --project "$BACKEND_PROJECT" &
BACKEND_PID=$!

(
  cd "$FRONTEND_DIR"
  npm run dev -- --host 127.0.0.1
) &
FRONTEND_PID=$!

cleanup() {
  kill "$BACKEND_PID" "$FRONTEND_PID" 2>/dev/null || true
}

trap cleanup EXIT INT TERM

echo "Backend:  http://localhost:5255"
echo "Frontend: http://127.0.0.1:5173"
echo "Press Ctrl+C to stop both processes."

wait
