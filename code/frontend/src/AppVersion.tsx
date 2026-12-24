import { useEffect, useState } from 'react'

/** Lädt und zeigt die vom Backend gelieferte Anwendungsversion an. */
export default function AppVersion() {
  const [version, setVersion] = useState('')

  useEffect(() => {
    const abort = new AbortController()
    fetch('/api/version', { cache: 'no-store', signal: abort.signal })
      .then(async (response) => {
        if (!response.ok) return null
        const payload: unknown = await response.json()
        return payload && typeof payload === 'object' && 'version' in payload && typeof payload.version === 'string'
          ? payload.version
          : null
      })
      .then((value) => { if (value) setVersion(value) })
      .catch(() => undefined)
    return () => abort.abort()
  }, [])

  if (!version) return null
  return <p className="dt-version">Version {version}</p>
}
