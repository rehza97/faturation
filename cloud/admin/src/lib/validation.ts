/**
 * Validation helpers for dashboard forms
 * Provides reusable zod schemas with French error messages
 * 
 * Note: Dashboard is French-only, so messages are hardcoded in French
 * Structure supports future i18n if needed
 */

import { z } from "zod"

/**
 * Algerian phone number regex pattern
 * Supports formats: 05XX XX XX XX, 06XX XX XX XX, 07XX XX XX XX, +2135XX XX XX XX
 */
const ALGERIAN_PHONE_REGEX = /^(0[5-7]|\+213[5-7])[0-9]{8}$/

/**
 * Algerian postal code regex pattern (5 digits)
 */
const ALGERIAN_POSTAL_CODE_REGEX = /^[0-9]{5}$/

/**
 * Arabic validation messages
 */
export const VALIDATION_MESSAGES = {
  required: "هذا الحقل مطلوب",
  email: "يرجى إدخال بريد إلكتروني صالح",
  phone: "يرجى إدخال رقم هاتف صالح",
  phoneAlgerian: "يرجى إدخال رقم هاتف جزائري صالح (مثال: 05XX XX XX XX)",
  passwordMin: (min: number) => `يجب أن تحتوي كلمة المرور على ${min} أحرف على الأقل`,
  passwordMatch: "Les mots de passe ne correspondent pas",
  postalCode: "Veuillez entrer un code postal valide",
  postalCodeAlgerian: "الرمز البريدي الجزائري مكوّن من 5 أرقام",
  messageMin: (min: number) => `يجب أن تحتوي الرسالة على ${min} أحرف على الأقل`,
  terms: "يجب قبول الشروط العامة",
  dateRange: "يجب أن يكون تاريخ النهاية بعد تاريخ البداية",
  discountValue: "يجب أن تكون قيمة الخصم أكبر من 0",
  percentage: "يجب أن تكون النسبة بين 0 و100",
  ratingRequired: "يرجى اختيار تقييم",
  quantityMin: (min: number) => `يجب أن تكون الكمية ${min} على الأقل`,
  priceMin: "يجب أن يكون السعر أكبر من 0",
  skuRequired: "Le SKU est requis",
  nameRequired: "Le nom est requis",
  dateRequired: "La date est requise",
  dateInvalid: "Date invalide",
  numberMin: (min: number) => `يجب أن تكون القيمة ${min} على الأقل`,
  numberMax: (max: number) => `يجب ألا تتجاوز القيمة ${max}`,
  positiveNumber: "يجب أن تكون القيمة أكبر من 0",
  integer: "يجب أن تكون القيمة عددًا صحيحًا",
} as const

/**
 * Create a zod string schema with required validation
 */
export function createRequiredString(message: string = VALIDATION_MESSAGES.required) {
  return z.string().min(1, message)
}

/**
 * Create a zod email schema with validation
 */
export function createEmailSchema(message: string = VALIDATION_MESSAGES.email) {
  return z.string().email(message)
}

/**
 * Create a zod phone schema with Algerian format validation
 */
export function createPhoneSchema(
  message: string = VALIDATION_MESSAGES.phone,
  algerianMessage: string = VALIDATION_MESSAGES.phoneAlgerian
) {
  return z
    .string()
    .min(1, message)
    .refine(
      (val) => {
        // Remove spaces and dashes for validation
        const cleaned = val.replace(/[\s-]/g, "")
        return ALGERIAN_PHONE_REGEX.test(cleaned)
      },
      { message: algerianMessage }
    )
}

/**
 * Create a zod phone schema with basic validation (min length)
 */
export function createBasicPhoneSchema(message: string = VALIDATION_MESSAGES.phone) {
  return z.string().min(8, message)
}

/**
 * Create a zod password schema with minimum length
 */
export function createPasswordSchema(
  minLength: number,
  message: string = VALIDATION_MESSAGES.passwordMin(minLength)
) {
  return z.string().min(minLength, message)
}

/**
 * Create a zod postal code schema with Algerian format validation
 */
export function createPostalCodeSchema(
  message: string = VALIDATION_MESSAGES.postalCode,
  algerianMessage: string = VALIDATION_MESSAGES.postalCodeAlgerian
) {
  return z
    .string()
    .min(1, message)
    .refine(
      (val) => ALGERIAN_POSTAL_CODE_REGEX.test(val),
      { message: algerianMessage }
    )
}

/**
 * Create a zod postal code schema with basic validation (min length)
 */
export function createBasicPostalCodeSchema(message: string = VALIDATION_MESSAGES.postalCode) {
  return z.string().min(4, message)
}

/**
 * Create a zod message schema with minimum length
 */
export function createMessageSchema(
  minLength: number,
  message: string = VALIDATION_MESSAGES.messageMin(minLength)
) {
  return z.string().min(minLength, message)
}

/**
 * Create a zod percentage schema (0-100)
 */
export function createPercentageSchema(message: string = VALIDATION_MESSAGES.percentage) {
  return z
    .number()
    .min(0, message)
    .max(100, message)
}

/**
 * Create a zod positive number schema
 */
export function createPositiveNumberSchema(message: string = VALIDATION_MESSAGES.positiveNumber) {
  return z.number().positive(message)
}

/**
 * Create a zod integer schema
 */
export function createIntegerSchema(message: string = VALIDATION_MESSAGES.integer) {
  return z.number().int(message)
}

/**
 * Create a zod number schema with min/max
 */
export function createNumberSchema(
  min?: number,
  max?: number,
  minMessage?: string,
  maxMessage?: string
) {
  let schema = z.number()
  if (min !== undefined) {
    schema = schema.min(min, minMessage || VALIDATION_MESSAGES.numberMin(min))
  }
  if (max !== undefined) {
    schema = schema.max(max, maxMessage || VALIDATION_MESSAGES.numberMax(max))
  }
  return schema
}

/**
 * Create a zod date range schema validator
 * Note: This should be used with .and() to combine with the main schema
 */
export function createDateRangeSchema(
  startDateField: string,
  endDateField: string,
  message: string = VALIDATION_MESSAGES.dateRange
) {
  return z.object({}).refine(
    (data: any) => {
      if (!data[startDateField] || !data[endDateField]) return true // Let required validation handle empty dates
      const start = new Date(data[startDateField])
      const end = new Date(data[endDateField])
      return end > start
    },
    {
      message,
      path: [endDateField],
    }
  )
}

/**
 * Create a zod date schema
 */
export function createDateSchema(message: string = VALIDATION_MESSAGES.dateRequired) {
  return z.string().min(1, message)
}
