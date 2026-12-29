const CACHE_NAME = 'weverein-shell-v4'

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
    event.respondWith(
      fetch(request)
        .then((response) => {
          if (response.ok) {
            const copy = response.clone()
            caches.open(CACHE_NAME).then((cache) => cache.put('/index.html', copy))
          }
          return response
        })
        .catch(() => caches.match('/index.html')),
    )
    return
  }

  const isStatic = url.pathname.startsWith('/assets/') || /\.(?:js|css|woff2?|png|svg|ico|webmanifest)$/i.test(url.pathname)
  if (!isStatic) return
  event.respondWith(
    caches.match(request).then((cached) => {
      if (cached) return cached
      return fetch(request).then((response) => {
        if (response.ok) {
          const copy = response.clone()
          caches.open(CACHE_NAME).then((cache) => cache.put(request, copy))
        }
        return response
      })
    }),
  )
})
