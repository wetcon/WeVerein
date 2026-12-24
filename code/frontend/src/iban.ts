/** Entfernt Leerzeichen und vereinheitlicht die Schreibweise einer IBAN. */
export function normalizeIban(value: string) {
  return value.replace(/\s+/g, '').toUpperCase()
}

/** Prüft Grundformat und ISO-13616-Prüfziffer der normalisierten IBAN. */
export function isValidIban(value: string) {
  const iban = normalizeIban(value)
  if (iban.length < 15 || iban.length > 34) return false
  if (iban.startsWith('DE') && (iban.length !== 22 || [...iban.slice(4)].some((character) => !/[0-9]/.test(character)))) return false
  if (!/^[A-Z]{2}[0-9]{2}[A-Z0-9]+$/.test(iban)) return false
  const reordered = iban.slice(4) + iban.slice(0, 4)
  let remainder = 0
  for (const character of reordered) {
    if (character >= '0' && character <= '9') remainder = (remainder * 10 + Number(character)) % 97
    else {
      const number = character.charCodeAt(0) - 65 + 10
      remainder = (remainder * 100 + number) % 97
    }
  }
  return remainder === 1
}
