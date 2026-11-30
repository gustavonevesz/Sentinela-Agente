import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwind from '@tailwindcss/vite'
import { fileURLToPath } from 'node:url'

export default defineConfig({
  plugins: [react(), tailwind()],
  server: {
    host: '127.0.0.1',
    strictPort: true,
    fs: {
      allow: [
        fileURLToPath(new URL('.', import.meta.url)),
        fileURLToPath(new URL('../../design', import.meta.url)),
      ],
    },
    proxy: {
      '/health': 'http://127.0.0.1:5074',
      '/api': 'http://127.0.0.1:5074',
    },
  },
})
