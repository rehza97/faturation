import { AxiosError } from "axios";

export interface ApiErrorResponse {
  error?: {
    code?: string;
    message?: string;
    details?: Record<string, any>;
  };
  detail?:
    | string
    | { code?: string; message?: string; details?: Record<string, any> }
    | Array<{ loc?: (string | number)[]; msg?: string; type?: string }>;
}

/** Known backend `detail` strings translated to Arabic for display in the UI. */
const KNOWN_DETAIL_AR: Record<string, string> = {
  "Invalid credentials": "البريد الإلكتروني أو كلمة المرور غير صحيحة.",
  "Account disabled": "تم تعطيل هذا الحساب.",
  "Email already registered": "هذا البريد مسجّل مسبقًا.",
  "Phone number already registered": "رقم الهاتف مسجّل مسبقًا لحساب آخر.",
  "Registry number already registered": "رقم الجدول الكبير مسجّل مسبقًا لحساب آخر.",
  "This registry number is already linked to an account": "رقم الجدول الكبير مرتبط بحساب آخر.",
  "Email, phone, or registry number already registered":
    "البريد الإلكتروني أو الهاتف أو رقم الجدول مسجّل مسبقًا.",
  "Email or phone already registered": "البريد الإلكتروني أو الهاتف مسجّل مسبقًا.",
  "Registry number is required": "رقم الجدول الكبير مطلوب.",
  "Lawyer approval required": "لم تتم الموافقة على الملف المهني بعد.",
  "Lawyer token required": "يجب تسجيل الدخول كمحامٍ للوصول لهذه الخدمة.",
  "Lawyer not found": "لم يُعثر على الحساب.",
  "Not authenticated": "لم يتم تسجيل الدخول.",
  "CSRF token missing or invalid": "انتهت صلاحية الجلسة. سجّل الدخول من جديد.",
  "Session expired": "انتهت الجلسة.",
  "Session invalid": "الجلسة غير صالحة.",
  "Invalid refresh token": "رمز التحديث غير صالح.",
  "Invalid token type": "نوع الرمز غير صالح.",
  "Invalid payload": "بيانات الرمز غير صالحة.",
  "User invalid": "المستخدم غير صالح.",
  "Current password incorrect": "كلمة المرور الحالية غير صحيحة.",
  "Current password is incorrect or missing": "كلمة المرور الحالية غير صحيحة أو غير مُدخلة.",
  "Email cannot be empty": "البريد الإلكتروني لا يمكن أن يكون فارغًا.",
  "Phone cannot be empty": "رقم الهاتف لا يمكن أن يكون فارغًا.",
  "Verify the email change before other account changes":
    "يجب تأكيد تغيير البريد الإلكتروني أولًا قبل إجراء تغييرات أخرى.",
  "Invalid or expired code": "الرمز غير صحيح أو منتهي الصلاحية.",
  "Court not found": "المحكمة غير موجودة.",
  "Court does not match selected location": "المحكمة المختارة لا تطابق الموقع المحدد.",
  "Wilaya not enabled": "هذه الولاية غير مفعّلة حاليًا.",
  "Notification not found": "الإشعار غير موجود.",
  "Too many attempts, try again later": "محاولات كثيرة جدًا، حاول لاحقًا.",
  "Authentication temporarily unavailable": "خدمة تسجيل الدخول غير متوفرة مؤقتًا، حاول بعد قليل.",
  "2FA required": "التحقق بخطوتين مطلوب لإكمال تسجيل الدخول.",
  "2FA not enabled": "التحقق بخطوتين غير مفعّل لهذا الحساب.",
};

/**
 * Turns a pydantic 422 `detail` array into one readable string, joining
 * every field's message (not just the first) so the user sees everything
 * that needs fixing.
 */
function joinValidationErrors(detail: Array<{ msg?: string }>): string | null {
  const messages = detail.map((item) => item?.msg).filter((m): m is string => !!m);
  if (messages.length === 0) return null;
  return messages.join("، ");
}

/** Translates a known backend `detail` string to Arabic; returns it unchanged otherwise. */
export function translateApiDetail(detail: string): string {
  return KNOWN_DETAIL_AR[detail] ?? detail;
}

/**
 * Extract a specific, user-facing error message from an error object.
 * Always prefers the backend's actual reason (translated when recognized,
 * shown as-is otherwise) over a generic fallback — only falls back to
 * `fallback` when the response carries no usable detail at all (e.g. a
 * network failure).
 */
export function getApiErrorMessage(error: unknown, fallback = "حدث خطأ غير متوقع، حاول مرة أخرى."): string {
  if (error instanceof Error) {
    const axiosError = error as AxiosError<ApiErrorResponse>;
    const data = axiosError.response?.data;
    if (data) {
      if (data.error?.message) return translateApiDetail(data.error.message);

      const detail = data.detail;
      if (typeof detail === "string") return translateApiDetail(detail);
      if (Array.isArray(detail)) {
        const joined = joinValidationErrors(detail);
        if (joined) return joined;
      } else if (detail && typeof detail === "object" && detail.message) {
        return translateApiDetail(detail.message);
      }
    }
    if (!axiosError.response) {
      return "تعذّر الاتصال بالخادم. تحقق من الشبكة.";
    }
  }
  return fallback;
}

/** @deprecated use {@link getApiErrorMessage} instead. */
export function extractErrorMessage(error: unknown): string {
  return getApiErrorMessage(error, "حدث خطأ غير متوقع، حاول مرة أخرى.");
}

/**
 * Extract error code from an error object
 */
export function extractErrorCode(error: unknown): string | null {
  const axiosError = error as AxiosError<ApiErrorResponse>;
  if (axiosError.response?.data) {
    const data = axiosError.response.data;
    return (
      data.error?.code ??
      (typeof data.detail === "object" && !Array.isArray(data.detail) ? data.detail?.code ?? null : null)
    );
  }
  return null;
}

/**
 * Extract error details from an error object
 */
export function extractErrorDetails(
  error: unknown,
): Record<string, any> | null {
  const axiosError = error as AxiosError<ApiErrorResponse>;
  if (axiosError.response?.data) {
    const data = axiosError.response.data;
    return (
      data.error?.details ??
      (typeof data.detail === "object" && !Array.isArray(data.detail) ? data.detail?.details ?? null : null)
    );
  }
  return null;
}
