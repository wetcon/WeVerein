FROM node:24-alpine AS build
WORKDIR /frontend

COPY code/frontend/package.json code/frontend/package-lock.json ./
RUN npm ci

COPY code/frontend/ ./
RUN npm run build

FROM nginx:1.27-alpine
RUN apk add --no-cache openssl

COPY --from=build /frontend/dist /usr/share/nginx/html
COPY code/frontend/docker-entrypoint.sh /usr/local/bin/weverein-entrypoint
RUN chmod +x /usr/local/bin/weverein-entrypoint && rm -f /etc/nginx/conf.d/default.conf

ENV HTTP_PORT=8080 \
    HTTPS_ENABLED=false \
    HTTPS_PORT=8443 \
    API_UPSTREAM=http://api:8080

EXPOSE 8080 8443

ENTRYPOINT ["/usr/local/bin/weverein-entrypoint"]
CMD ["nginx", "-g", "daemon off;"]
