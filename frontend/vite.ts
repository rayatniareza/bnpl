import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwind from '@tailwindcss/vite'
import { readFileSync } from 'node:fs'
const fontLicense = new URL(
  './packages/design-tokens/node_modules/@fontsource-variable/vazirmatn/LICENSE',
  import.meta.url,
)
export const config = (app: 'customer' | 'merchant' | 'gateway' | 'backoffice', port: number) =>
  defineConfig(({ command }) => {
    const httpDemo = command === 'build' && process.env.RY_HTTP_DEMO === '1'
    return {
      base: httpDemo ? `/${app}/` : process.env.VITE_BASE_PATH || '/',
      define: { 'import.meta.env.RY_HTTP_DEMO': JSON.stringify(httpDemo ? '1' : '0') },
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
        strictPort: true,
      },
    }
  })
