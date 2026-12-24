import BrandWordmark from './BrandWordmark'

type OrganizationBrandProps = {
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  onImageError?: () => void
}

type OrganizationLogoViewProps = {
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  preview?: boolean
  onImageError?: () => void
}

/** Zeigt das feste WeVerein-App-Icon getrennt von der Vereinskennung an. */
export default function OrganizationBrand({
  organizationName, organizationLogoUrl, organizationLogoError, onImageError,
}: OrganizationBrandProps) {
  const product = <div className="dt-branding__product">
    <img className="dt-branding__icon" src="/favicon.png" alt="WeVerein-App-Icon" />
    <p className="dt-brand"><BrandWordmark onDark /></p>
  </div>
  const club = organizationName && <div className="club-brand">
    {(organizationLogoUrl || organizationLogoError) && <OrganizationLogoView
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      onImageError={onImageError}
    />}
    <strong>{organizationName}</strong>
  </div>
  return <div className="dt-branding">{product}{club}</div>
}

/** Zeigt das Vereinslogo mit Alternativtext oder ohne Logo den Vereinsnamen. */
export function OrganizationLogoView({
  organizationName, organizationLogoUrl, organizationLogoError, preview = false, onImageError,
}: OrganizationLogoViewProps) {
  if (organizationLogoError) {
    return <p className="dt-error dt-branding__error" role="alert">{organizationLogoError}</p>
  }
  if (organizationLogoUrl) {
    return (
      <img
        className={`dt-organization-logo${preview ? ' dt-organization-logo--preview' : ''}`}
        src={organizationLogoUrl}
        alt={organizationName}
        onError={onImageError}
      />
    )
  }
  return <span className="dt-organization-logo__fallback">{organizationName}</span>
}
