import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwind from '@tailwindcss/vite'
import { readFileSync } from 'node:fs'
const fontLicense = new URL(
  './packages/design-tokens/node_modules/@fontsource-variable/vazirmatn/LICENSE',
  import.meta.url,
)
export const config = (port: number) =>
  defineConfig({
    base: process.env.VITE_BASE_PATH || '/',
    plugins: [
      react(),
      tailwind(),
      {
        name: 'font-license',
        apply: 'build',
        generateBundle() {
          this.emitFile({
            type: 'asset',
            fileName: 'Vazirmatn-LICENSE.txt',
            source: readFileSync(fontLicense),
          })
        },
      },
    ],
    server: { 
      host: '0.0.0.0',
      port, 
      strictPort: true },
  })
