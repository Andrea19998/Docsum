import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
    plugins: [react()],
    server: {
      proxy: {
        '/api': {
          target: 'http://localhost:5119',
          // Keep the browser's Host (localhost:5173): the API builds Google's redirect URL from it.
          changeOrigin: false,
          secure: false,
        },
      },
    },
 })
