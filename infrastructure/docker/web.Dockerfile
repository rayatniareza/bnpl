FROM node:24.11.0-bookworm-slim@sha256:76d0ed0ed93bed4f4376211e9d8fddac4d8b3fbdb54cc45955696001a3c91152
RUN npm install -g pnpm@10.28.2 && mkdir /workspace && chown node:node /workspace
WORKDIR /workspace
USER node
COPY --chown=node:node package.json pnpm-lock.yaml pnpm-workspace.yaml ./
RUN pnpm fetch
COPY --chown=node:node frontend frontend
RUN pnpm install --offline --frozen-lockfile
CMD ["sh", "-c", "exec pnpm --filter @ry/$APP dev --host 0.0.0.0 --port 5173 --strictPort"]
