import { useEffect, useState } from 'react'
import BrandWordmark from './BrandWordmark'

type PublicOrganization = { name: string; hasLogo: boolean }

/** Zeigt das WeVerein-Logo sowie Vereinslogo und Vereinsname auf den Anmeldeseiten, ohne die Anmeldung bei Ladefehlern zu blockieren. */
export default function LoginOrganization() {
  const [organization, setOrganization] = useState<PublicOrganization | null>(null)
  const [logoFailed, setLogoFailed] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/public/organization', { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (response.status === 200) setOrganization(await response.json() as PublicOrganization)
      })
      .catch(() => { /* Die Anmeldung bleibt ohne Vereinskennung nutzbar. */ })
    return () => controller.abort()
  }, [])

  return <div className="login-brand">
    <div className="dt-branding__product">
      <img className="dt-branding__icon" src="/favicon.png" alt="WeVerein-App-Icon" />
      <p className="dt-brand"><BrandWordmark /></p>
    </div>
    {organization && <div className="login-organization">
      {organization.hasLogo && !logoFailed && <img src="/api/public/organization/logo" alt={organization.name} onError={() => setLogoFailed(true)} />}
      <div>
        <strong>{organization.name}</strong>
        {logoFailed && <p>Das Vereinslogo konnte nicht geladen werden.</p>}
      </div>
    </div>}
  </div>
}
