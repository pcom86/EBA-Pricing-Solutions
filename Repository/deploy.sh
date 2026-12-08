#!/usr/bin/env bash

set -euo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"

: "${PGHOST:?Set PGHOST to the PostgreSQL server host}"
: "${PGUSER:?Set PGUSER to the PostgreSQL username}"
: "${PGDATABASE:?Set PGDATABASE to the target database}"

if ! command -v psql >/dev/null 2>&1; then
    echo "psql is required but was not found in PATH" >&2
    exit 1
fi

FILES=(
    000_create_schema.sql
    product_family.sql
    product_variant.sql
    status_code.sql
    error_code.sql
    code_set.sql
    staff.sql
    case_.sql
    product.sql
    scheme.sql
    quote.sql
    quote_version.sql
    scheme_category.sql
    quote_product.sql
    category_config.sql
    stored_object.sql
    quote_input.sql
    engine_version.sql
    basis_version.sql
    assumption_version.sql
    run.sql
    run_quote.sql
    run_status_event.sql
    run_output.sql
    member_identity.sql
    run_member.sql
    member_edit.sql
    member_pricing_result.sql
    ext_fc_rate_result.sql
    pricing_result.sql
    scheme_snapshot.sql
)

PSQL_ARGS=(-h "$PGHOST" -U "$PGUSER" -d "$PGDATABASE" -v ON_ERROR_STOP=1)
if [[ -n "${PGPORT:-}" ]]; then
    PSQL_ARGS+=(-p "$PGPORT")
fi

for f in "${FILES[@]}"; do
    sql_file="$SCRIPT_DIR/$f"
    if [[ ! -f "$sql_file" ]]; then
        printf 'SQL file not found: %s\n' "$sql_file" >&2
        exit 1
    fi

    printf 'Running %s\n' "$f"
    psql -X "${PSQL_ARGS[@]}" -f "$sql_file"
done
