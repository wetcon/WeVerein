import { useId, useLayoutEffect, useRef } from 'react'
import type { ComponentProps, ReactNode } from 'react'
import NavigationIcon from './NavigationIcon'

type IconName = ComponentProps<typeof NavigationIcon>['name']

type MemberRowProps = {
  icon: IconName
  title: string
  detail?: ReactNode
  extra?: ReactNode
  href?: string
  external?: boolean
  onClick?: () => void
  disabled?: boolean
}

/** Zeigt eine Listenzeile der Mitglieder-App, die bei Bedarf eine Ansicht oder einen anderen Bereich öffnet. */
export function MemberRow({ icon, title, detail, extra, href, external = false, onClick, disabled }: MemberRowProps) {
  const content = <>
    <NavigationIcon name={icon} />
    <span className="member-row__text"><strong>{title}</strong>{detail && <span>{detail}</span>}</span>
    {extra}
    {(href || onClick) && <NavigationIcon name="profile" />}
  </>
  return <li>{href ? <a className="member-row" href={href} target={external ? '_blank' : undefined} rel={external ? 'noopener noreferrer' : undefined}>{content}</a>
    : onClick ? <button className="member-row" type="button" onClick={onClick} disabled={disabled}>{content}</button>
      : <div className="member-row">{content}</div>}</li>
}

/** Zeigt die Anfangsbuchstaben eines Mitglieds oder Gesprächs als dekoratives Kürzel. */
export function MemberInitials({ name }: { name: string }) {
  const words = name.trim().split(/\s+/)
  const initials = [words[0], words.length > 1 ? words.at(-1) : ''].map((word) => Array.from(word ?? '')[0] ?? '').join('')
  return <span className="member-initials" aria-hidden="true">{initials.toLocaleUpperCase('de-DE')}</span>
}

/** Zeigt eine Aktion als modales Blatt am unteren Rand oder auf breiten Bildschirmen als Dialog. */
export function MemberSheet({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const headingId = useId()

  useLayoutEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  return <dialog className="member-sheet" ref={dialog} aria-labelledby={headingId}
    onCancel={(event) => { event.preventDefault(); onClose() }}
    onClick={(event) => { if (event.target === event.currentTarget) onClose() }}>
    <div className="member-sheet__content">
      <div className="member-sheet__head">
        <h2 id={headingId}>{title}</h2>
        <button className="dt-iconbtn" type="button" aria-label="Schließen" onClick={onClose}><NavigationIcon name="close" /></button>
      </div>
      {children}
    </div>
  </dialog>
}
