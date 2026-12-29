/** The contact of a customer is one free line: "0550 12 34 56, shop@example.com". */

export const emailIn = (contact: string) => contact.match(/[^\s,;<>]+@[^\s,;<>]+\.[^\s,;<>]+/)?.[0] ?? null;

/** The mobile number in the form WhatsApp wants (213550123456), or null. A fixed line has no WhatsApp. */
export function whatsAppNumber(contact: string): string | null {
  const digits = contact.replace(/(\d)[\s.\-()]+(?=\d)/g, "$1").match(/(?:\+|00)?\d{9,15}/)?.[0]?.replace(/^(\+|00)/, "");
  const national = digits?.replace(/^2130?/, "").replace(/^0/, "");
  return national && /^[567]\d{8}$/.test(national) ? `213${national}` : null;
}
