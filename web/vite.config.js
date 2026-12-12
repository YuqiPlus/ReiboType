import { createHash } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'

const offlineWorker = (files, revision) => `
const prefix = 'reibotype-shell:' + self.registration.scope + ':'
const version = prefix + ${JSON.stringify(revision)}
const assets = ${JSON.stringify(files)}
const scope = self.registration.scope
self.addEventListener('install', event => {
  event.waitUntil(caches.open(version).then(cache => cache.addAll(assets)).then(() => self.skipWaiting()))
})
self.addEventListener('activate', event => {
  event.waitUntil(caches.keys().then(keys =>
    Promise.all(keys.filter(key => key.startsWith(prefix) && key !== version).map(key => caches.delete(key)))
  ).then(() => self.clients.claim()))
})
self.addEventListener('fetch', event => {
  const { request } = event
  if (request.method !== 'GET' || !request.url.startsWith(scope)) return
  if (request.mode === 'navigate') {
    event.respondWith(fetch(request).catch(() => caches.open(version).then(cache => cache.match('index.html', { ignoreVary: true }))))
    return
  }
  if (assets.includes(request.url.slice(scope.length))) {
    event.respondWith(caches.open(version).then(cache => cache.match(request, { ignoreVary: true })).then(saved => saved || fetch(request)))
  }
})
`

export default defineConfig(({ mode }) => ({
  base: './',
  plugins: [vue(), {
    name: 'reibotype-offline',
    apply: (_config, { command }) => command === 'build' && !['macos', 'android'].includes(mode),
    enforce: 'post',
    generateBundle: {
      order: 'post',
      handler(_options, bundle) {
        const files = Object.keys(bundle).filter(file => !file.endsWith('.map')).sort()
        const hash = createHash('sha256').update(offlineWorker.toString())
        for (const file of files) hash.update(bundle[file].code ?? bundle[file].source)
        this.emitFile({
          type: 'asset',
          fileName: 'sw.js',
          source: offlineWorker(files, hash.digest('hex').slice(0, 16)),
        })
      },
    },
  }],
  server: { fs: { allow: [fileURLToPath(new URL('..', import.meta.url))] } },
  build: {
    assetsInlineLimit: 0,
    ...(mode === 'macos' && { target: 'safari17' }),
    ...(mode === 'android' && {
      target: 'chrome103',
      rolldownOptions: {
        output: {
          // Android's asset merger expands .gz and strips its suffix.
          assetFileNames: asset => asset.names.some(name => name.endsWith('.gz'))
            ? 'assets/[name]-[hash].bin' : 'assets/[name]-[hash][extname]',
        },
      },
    }),
  },
}))
