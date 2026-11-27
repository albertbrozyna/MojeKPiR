#!/bin/sh
# Lokalny magazyn S3 (SeaweedFS, Apache-2.0). Tożsamości S3 budowane ze zmiennych środowiskowych:
# - admin: zarządzanie (tylko inicjalizacja bucketu przez storage-init),
# - app:   odczyt/zapis/listowanie wyłącznie w buckecie aplikacji.
set -eu

: "${S3_BUCKET:?}"
: "${S3_ADMIN_ACCESS_KEY:?}"
: "${S3_ADMIN_SECRET_KEY:?}"
: "${S3_APP_ACCESS_KEY:?}"
: "${S3_APP_SECRET_KEY:?}"

umask 077
cat > /tmp/s3.json <<JSON
{
  "identities": [
    {
      "name": "admin",
      "credentials": [{ "accessKey": "${S3_ADMIN_ACCESS_KEY}", "secretKey": "${S3_ADMIN_SECRET_KEY}" }],
      "actions": ["Admin", "Read", "Write", "List", "Tagging"]
    },
    {
      "name": "mojekpir-app",
      "credentials": [{ "accessKey": "${S3_APP_ACCESS_KEY}", "secretKey": "${S3_APP_SECRET_KEY}" }],
      "actions": ["Read:${S3_BUCKET}", "Write:${S3_BUCKET}", "List:${S3_BUCKET}", "Tagging:${S3_BUCKET}"]
    }
  ]
}
JSON

exec weed server -dir=/data -ip.bind=0.0.0.0 -master.volumeSizeLimitMB=1024 -s3 -s3.port=8333 -s3.config=/tmp/s3.json
