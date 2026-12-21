FROM node:22-alpine AS build

WORKDIR /app

ARG VITE_API_URL=/api/v1
ARG VITE_WS_URL=
ARG VITE_SENTRY_DSN=
ARG VITE_ADMIN_EMAIL_DEFAULT=
ENV VITE_API_URL=$VITE_API_URL
ENV VITE_WS_URL=$VITE_WS_URL
ENV VITE_SENTRY_DSN=$VITE_SENTRY_DSN
ENV VITE_ADMIN_EMAIL_DEFAULT=$VITE_ADMIN_EMAIL_DEFAULT

COPY package*.json ./
RUN npm ci

COPY . .
RUN npm run build

FROM nginx:1.27-alpine

COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80
