// Arabic text/month names with Latin (0-9) digits and the Gregorian calendar.
export const LATN_LOCALE = 'ar-DZ-u-nu-latn-ca-gregory'

export const formatNumber = (n: number) => n.toLocaleString(LATN_LOCALE)
