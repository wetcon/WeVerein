const CACHE_NAME = 'weverein-shell-__CACHE_VERSION__'

self.addEventListener('push', (event) => {
  const { kind, id } = event.data?.json() ?? {}
  const body = kind === 'Changed' ? 'Ein Termin wurde geändert.' : kind === 'Cancelled' ? 'Ein Termin wurde abgesagt.' : 'Testnachricht'
  event.waitUntil(self.registration.showNotification('WeVerein', { body, icon: '/icon-192.png', badge: '/icon-192.png', tag: id || 'test', data: id }))
})

self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const id = event.notification.data
  event.waitUntil(self.clients.openWindow('/?mitgliederbereich=1' + (id ? '#hinweis=' + encodeURIComponent(id) : '')))
})

const CORE_ASSETS = [
  '/',
  '/index.html',
  '/favicon.png',
  '/icons.svg',
  '/manifest.webmanifest',
  '/icon-192.png',
  '/icon-512.png',
  '/apple-touch-icon.png',
]

/** Lädt eine Datei frisch vom Server und aktualisiert bei Erfolg den Cache-Eintrag. */
async function refreshFromNetwork(request, cacheKey = request) {
  const response = await fetch(request, { cache: 'no-cache' })
  if (response.ok) {
    const cache = await caches.open(CACHE_NAME)
    await cache.put(cacheKey, response.clone())
  }
  return response
}

/** Lädt eine Datei revalidiert vom Server und verwendet den Cache nur als Offline-Rückfall. */
async function networkFirst(request, cacheKey = request) {
  try {
    return await refreshFromNetwork(request, cacheKey)
  } catch {
    const cached = await caches.match(cacheKey)
    if (cached) return cached
    return new Response('Offline', { status: 503, headers: { 'Content-Type': 'text/plain; charset=utf-8' } })
  }
}

/** Liefert gehashte Build-Dateien aus dem Cache und lädt nur fehlende Einträge vom Server. */
async function cacheFirst(request) {
  const cached = await caches.match(request)
  if (cached) return cached
  const response = await fetch(request)
  if (response.ok) {
    const cache = await caches.open(CACHE_NAME)
    await cache.put(request, response.clone())
  }
  return response
}

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(CACHE_NAME).then((cache) => cache.addAll(CORE_ASSETS)).then(() => self.skipWaiting()))
})

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((key) => key !== CACHE_NAME).map((key) => caches.delete(key))))
      .then(() => self.clients.claim()),
  )
})

self.addEventListener('fetch', (event) => {
  const request = event.request
  if (request.method !== 'GET') return
  const url = new URL(request.url)
  if (url.origin !== self.location.origin) return
  if (url.pathname.startsWith('/api/')) return

  if (request.mode === 'navigate') {
    event.respondWith(networkFirst(request, '/index.html'))
    return
  }

  if (url.pathname.startsWith('/assets/')) {
    event.respondWith(cacheFirst(request))
    return
  }

  const isStatic = /\.(?:js|css|woff2?|png|svg|ico|webmanifest)$/i.test(url.pathname)
  if (!isStatic) return
  event.respondWith(networkFirst(request))
})
