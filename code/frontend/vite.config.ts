import { createHash } from 'node:crypto'
import { readdirSync, readFileSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv, type Plugin } from 'vite'

/** Stempelt einen aus dem Build-Inhalt abgeleiteten Cache-Namen in den Service Worker. */
function serviceWorkerCacheVersion(): Plugin {
  return {
    name: 'weverein-service-worker-cache-version',
    apply: 'build',
    closeBundle() {
      const dist = resolve(process.cwd(), 'dist')
      /** Sammelt alle Dateien eines Verzeichnisses rekursiv ein. */
      const collect = (directory: string): string[] =>
        readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
          const path = join(directory, entry.name)
          return entry.isDirectory() ? collect(path) : [path]
        })
      const hash = createHash('sha256')
      for (const file of collect(dist).sort()) {
        const relative = file.slice(dist.length + 1).replaceAll('\\', '/')
        if (relative === 'sw.js') continue
        hash.update(relative)
        hash.update(readFileSync(file))
      }
      const swFile = join(dist, 'sw.js')
      const source = readFileSync(swFile, 'utf8')
      const marker = '__CACHE_VERSION__'
      if (!source.includes(marker)) throw new Error('Service-Worker enthält keinen Cache-Versionsplatzhalter.')
      writeFileSync(swFile, source.replaceAll(marker, hash.digest('hex').slice(0, 16)))
    },
  }
}

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '')
  const apiProxy = { '/api': { target: env.VITE_API_PROXY_TARGET || 'http://localhost:5246', changeOrigin: true } }

  return {
    plugins: [react(), serviceWorkerCacheVersion()],
    server: { proxy: apiProxy },
    preview: { proxy: apiProxy },
  }
})
