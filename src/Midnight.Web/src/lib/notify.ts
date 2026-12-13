import { sileo } from "sileo";
import { ApiError } from "@/api/client";
import { getTranslations } from "@/i18n";

// All toasts of the panel go through these helpers (Sileo, https://sileo.aaryan.design), so the look stays the same
// everywhere and the library can be swapped in one place.

function errorText(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

/** Title and description of an error: api errors show their title with the detail below it */
function errorOptions(error: unknown) {
  const message = errorText(error);

  if (error instanceof ApiError && error.title && error.title !== message)
    return { title: error.title, description: message };

  return { title: getTranslations()("Common.Error"), description: message };
}

export function notifySuccess(message: string, description?: string) {
  sileo.success({ title: message, description });
}

export function notifyInfo(message: string, description?: string) {
  sileo.info({ title: message, description });
}

export function notifyWarning(message: string, description?: string) {
  sileo.warning({ title: message, description });
}

/** Shows an error or a plain message as error toast */
export function notifyError(error: unknown) {
  sileo.error(typeof error === "string" ? { title: error } : errorOptions(error));
}

/**
 * Loading toast that turns into a success or error toast when the work is done.
 * Returns the result, or undefined when it failed (the error is already shown).
 */
export async function notifyTask<T>(
  work: () => Promise<T>,
  messages: { loading: string; success: string | ((result: T) => string) },
): Promise<T | undefined> {
  try {
    return await sileo.promise(work, {
      loading: { title: messages.loading },
      success: (result) => ({ title: typeof messages.success === "function" ? messages.success(result) : messages.success }),
      error: (error) => errorOptions(error),
    });
  } catch {
    return undefined;
  }
}
