type BrandWordmarkProps = {
  /** Verwendet die helle W-Variante für dunkle Hintergründe. */
  onDark?: boolean
}

/** Zeigt das Wortzeichen WeVerein. mit dem Wetcon-W als Bild und dem Rest als Text. */
export default function BrandWordmark({ onDark = false }: BrandWordmarkProps) {
  return (
    <span className="dt-brand__word">
      <img
        className="dt-brand__w"
        src={onDark ? '/wetcon-w-light.png' : '/wetcon-w.png'}
        alt="W"
      />
      <span className="dt-brand__we">e</span>Verein<span className="dt-dot">.</span>
    </span>
  )
}
