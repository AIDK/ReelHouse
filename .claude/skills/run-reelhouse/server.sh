#!/usr/bin/env bash
# Usage: .claude/skills/run-reelhouse/server.sh start|stop|status   (run from repo root)
# Starts Reelhouse on 127.0.0.1:7420 with a throwaway data folder (/tmp/rh-data) and logs to /tmp/rh.log.
set -u
PIDF=/tmp/rh.pid
case "${1:-}" in
  start)
    rm -rf /tmp/rh-data && mkdir -p /tmp/rh-data
    Reelhouse__DataFolder=/tmp/rh-data setsid nohup dotnet run --no-build --project src/Reelhouse.Web > /tmp/rh.log 2>&1 &
    echo $! > $PIDF
    for _ in $(seq 1 40); do
      [ "$(curl -s http://127.0.0.1:7420/health)" = Healthy ] && { echo "up (pid $(cat $PIDF))"; exit 0; }
      sleep 1
    done
    echo "did not become healthy; see /tmp/rh.log"; exit 1 ;;
  stop)
    # dotnet run spawns a child; kill the whole process group of the pid we started
    [ -f $PIDF ] && kill -- -"$(ps -o pgid= -p "$(cat $PIDF)" | tr -d ' ')" 2>/dev/null; rm -f $PIDF; echo stopped ;;
  status) curl -s http://127.0.0.1:7420/health; echo ;;
  *) echo "usage: $0 start|stop|status"; exit 2 ;;
esac
