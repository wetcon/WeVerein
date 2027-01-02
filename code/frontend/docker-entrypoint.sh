#!/bin/sh
set -eu

http_port="${HTTP_PORT:-8080}"
https_enabled="${HTTPS_ENABLED:-false}"
https_port="${HTTPS_PORT:-8443}"
public_https_port="${HTTPS_PUBLIC_PORT:-$https_port}"
api_upstream="${API_UPSTREAM:-http://api:8080}"
tls_dir="/etc/nginx/tls"

mkdir -p /etc/nginx/conf.d "$tls_dir"

if [ "$https_enabled" = "true" ]; then
    if [ -z "${TLS_CERT_PATH:-}" ] || [ -z "${TLS_CERT_PASSWORD:-}" ]; then
        echo "HTTPS ist aktiviert, aber TLS_CERT_PATH oder TLS_CERT_PASSWORD fehlt." >&2
        exit 1
    fi
    if [ ! -f "$TLS_CERT_PATH" ]; then
        echo "Die Zertifikatsdatei wurde nicht gefunden: $TLS_CERT_PATH" >&2
        exit 1
    fi
    if ! openssl pkcs12 -in "$TLS_CERT_PATH" -clcerts -nokeys -passin env:TLS_CERT_PASSWORD -out "$tls_dir/server.crt" >/dev/null 2>&1 \
       || ! openssl pkcs12 -in "$TLS_CERT_PATH" -nocerts -nodes -passin env:TLS_CERT_PASSWORD -out "$tls_dir/server.key" >/dev/null 2>&1; then
        echo "Das TLS-Zertifikat konnte nicht geladen werden. Pfad und Kennwort prüfen." >&2
        exit 1
    fi
    chmod 600 "$tls_dir/server.key"
fi

cat > /etc/nginx/conf.d/default.conf <<EOF
server {
    listen ${http_port} default_server;
    server_name _;
    location = /healthz {
        access_log off;
        add_header Content-Type text/plain;
        return 200 "ok";
    }
    location / {
        return 301 https://\$host:${public_https_port}\$request_uri;
    }
}
EOF

if [ "$https_enabled" != "true" ]; then
    cat > /etc/nginx/conf.d/default.conf <<EOF
server {
    listen ${http_port} default_server;
    server_name _;
    root /usr/share/nginx/html;
    index index.html;
    add_header X-Content-Type-Options "nosniff" always;
    add_header Referrer-Policy "strict-origin-when-cross-origin" always;
    add_header X-Permitted-Cross-Domain-Policies "none" always;
    add_header Permissions-Policy "camera=(), microphone=(), geolocation=()" always;
    location = /index.html {
        expires -1;
        try_files \$uri =404;
    }
    location = /sw.js {
        expires -1;
        try_files \$uri =404;
    }
    location = /manifest.webmanifest {
        expires -1;
        try_files \$uri =404;
    }
    location = /healthz {
        access_log off;
        add_header Content-Type text/plain;
        return 200 "ok";
    }
    location /api/ {
        proxy_pass ${api_upstream};
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto \$scheme;
        proxy_set_header X-Forwarded-Host \$host;
        proxy_read_timeout 120s;
        proxy_send_timeout 120s;
        client_max_body_size 55m;
    }
    location /api {
        proxy_pass ${api_upstream};
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto \$scheme;
        proxy_set_header X-Forwarded-Host \$host;
        proxy_read_timeout 120s;
        client_max_body_size 55m;
    }
    location /assets/ {
        try_files \$uri =404;
        expires 30d;
        add_header Cache-Control "public, immutable";
    }
    location / {
        try_files \$uri \$uri/ /index.html;
    }
}
EOF
else
    cat >> /etc/nginx/conf.d/default.conf <<EOF
server {
    listen ${https_port} ssl default_server;
    server_name _;
    ssl_certificate ${tls_dir}/server.crt;
    ssl_certificate_key ${tls_dir}/server.key;
    ssl_protocols TLSv1.2 TLSv1.3;
    root /usr/share/nginx/html;
    index index.html;
    add_header Strict-Transport-Security "max-age=31536000; includeSubDomains" always;
    add_header X-Content-Type-Options "nosniff" always;
    add_header Referrer-Policy "strict-origin-when-cross-origin" always;
    add_header X-Permitted-Cross-Domain-Policies "none" always;
    add_header Permissions-Policy "camera=(), microphone=(), geolocation=()" always;
    location = /index.html {
        expires -1;
        try_files \$uri =404;
    }
    location = /sw.js {
        expires -1;
        try_files \$uri =404;
    }
    location = /manifest.webmanifest {
        expires -1;
        try_files \$uri =404;
    }
    location = /healthz {
        access_log off;
        add_header Content-Type text/plain;
        return 200 "ok";
    }
    location /api/ {
        proxy_pass ${api_upstream};
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header X-Forwarded-Host \$host;
        proxy_read_timeout 120s;
        proxy_send_timeout 120s;
        client_max_body_size 55m;
    }
    location /api {
        proxy_pass ${api_upstream};
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header X-Forwarded-Host \$host;
        proxy_read_timeout 120s;
        client_max_body_size 55m;
    }
    location /assets/ {
        try_files \$uri =404;
        expires 30d;
        add_header Cache-Control "public, immutable";
    }
    location / {
        try_files \$uri \$uri/ /index.html;
    }
}
EOF
fi

exec nginx -g "daemon off;"
