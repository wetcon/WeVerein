/** Beschreibt einen zentral konfigurierten Ort als Vorschlag für Eingabefelder. */
export type LocationOption = {
  locationId: string
  name: string
  isActive?: boolean
}

type LocationInputProps = {
  id: string
  value: string
  locations: LocationOption[]
  onChange: (value: string) => void
  disabled?: boolean
}

/** Bietet aktive Orte der Organisation als Vorschläge an und erlaubt eine freie Überschreibung. */
export default function LocationInput({ id, value, locations, onChange, disabled }: LocationInputProps) {
  return <>
    <input
      id={id}
      className="dt-input"
      list={`${id}-options`}
      maxLength={200}
      placeholder="Ort auswählen oder eingeben"
      value={value}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
    />
    <datalist id={`${id}-options`}>
      {locations.filter((location) => location.isActive !== false)
        .map((location) => <option key={location.locationId} value={location.name} />)}
    </datalist>
  </>
}
