#!/usr/bin/env bash
# Creates the local PostgreSQL user and databases used by Development and the integration tests.
# Needs PostgreSQL 16 + PostGIS installed locally (or use: docker compose up db).
set -euo pipefail
sudo -u postgres psql -v ON_ERROR_STOP=1 <<'SQL'
DO $$ BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'grainroute') THEN
    CREATE ROLE grainroute LOGIN PASSWORD 'grainroute_dev' CREATEDB SUPERUSER;
  END IF;
END $$;
SQL
sudo -u postgres createdb -O grainroute grainroute 2>/dev/null || true
echo "Database ready: grainroute (user grainroute / grainroute_dev). The test database is created by the tests."
