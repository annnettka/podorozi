FROM node:22-alpine AS build
WORKDIR /src
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
ARG VITE_TELEGRAM_APP_URL
ARG VITE_SUPPORT_URL
ARG VITE_MAP_TILE_URL
ENV VITE_TELEGRAM_APP_URL=$VITE_TELEGRAM_APP_URL VITE_SUPPORT_URL=$VITE_SUPPORT_URL VITE_MAP_TILE_URL=$VITE_MAP_TILE_URL
RUN npm run build
FROM nginx:alpine
COPY --from=build /src/dist/ /usr/share/nginx/html/
COPY deploy/web/nginx.conf /etc/nginx/conf.d/default.conf
