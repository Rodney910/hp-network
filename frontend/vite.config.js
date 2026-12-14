import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { env } from 'node:process'

if (env.NETLIFY === 'true') {
  const api = URL.canParse(env.VITE_API_URL) ? new URL(env.VITE_API_URL) : null
  if (api?.protocol !== 'https:' || !/^\/api\/?$/.test(api.pathname) ||
      api.username || api.password || api.search || api.hash) {
    throw new Error('Define VITE_API_URL en Netlify con la URL HTTPS de la API terminada en /api.')
  }
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
})
