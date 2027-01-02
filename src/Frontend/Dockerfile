FROM node:22-alpine AS build
WORKDIR /frontend

COPY package*.json ./
RUN npm ci

COPY . .
# docker-compose.prod.yml passes nothing (production, with analytics); the local
# docker-compose.yml passes "production,local" so the local stack never reports to the live site.
ARG NG_CONFIGURATION=production
RUN npm run build -- --configuration ${NG_CONFIGURATION}

FROM nginx:1.27-alpine AS runtime
COPY --from=build /frontend/dist/Frontend/browser /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY security-headers.conf /etc/nginx/snippets/security-headers.conf
EXPOSE 80
