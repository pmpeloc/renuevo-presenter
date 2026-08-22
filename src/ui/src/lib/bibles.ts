// RVR1960 es la versión por defecto de la iglesia; si no está, la primera disponible.
export function preferredVersion<T extends { code: string }>(versions: T[]): T | undefined {
  return (
    versions.find((v) => v.code === 'RVR1960') ??
    versions.find((v) => v.code.includes('1960')) ??
    versions[0]
  );
}
