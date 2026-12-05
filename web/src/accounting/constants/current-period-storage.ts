/** Clave de sessionStorage del período elegido, por empresa: al recargar se conserva la elección. */
export const currentPeriodStorageKey = (companyPublicId: string): string => `accounting-engine.current-period.${companyPublicId}`
