FROM node:24.11.0-bookworm-slim@sha256:76d0ed0ed93bed4f4376211e9d8fddac4d8b3fbdb54cc45955696001a3c91152 AS build
WORKDIR /workspace
RUN npm install -g pnpm@10.28.2
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
RUN pnpm fetch
COPY frontend frontend
RUN pnpm install --offline --frozen-lockfile
ENV VITE_API_URL=https://ry-demo-api.invalid VITE_GATEWAY_URL=https://ry-demo-gateway.invalid
RUN pnpm --filter './frontend/apps/*' run build

FROM nginx:1.28.2-alpine@sha256:c0a1835db66828050200b8c72d6f289d5a7abfdae8b3a60d45431969e7f41975
COPY infrastructure/nginx/demo-web.conf /etc/nginx/conf.d/default.conf
COPY --from=build /workspace/frontend/apps/customer/dist /srv/customer
COPY --from=build /workspace/frontend/apps/merchant/dist /srv/merchant
COPY --from=build /workspace/frontend/apps/gateway/dist /srv/gateway
COPY --from=build /workspace/frontend/apps/backoffice/dist /srv/backoffice
