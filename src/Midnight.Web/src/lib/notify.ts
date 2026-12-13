import { sileo } from "sileo";
import { ApiError } from "@/api/client";
import { getTranslations } from "@/i18n";

// All toasts of the panel go through these helpers (Sileo, https://sileo.aaryan.design), so the look stays the same
// everywhere and the library can be swapped in one place.
// Sileo shows a short title in the pill and expands it to show the description (its morph animation), so every
// toast gets a short label as title and the actual message as description.

function label(key: "Success" | "Error" | "Info" | "Warning" | "Loading"): string {
  return getTranslations()(`Toast.${key}`);
}

function errorText(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

/** Title and description of an error: short api error titles are the label, the message goes below it */
function errorOptions(error: unknown) {
  const message = errorText(error);

  if (error instanceof ApiError && error.title && error.title !== message && error.title.length <= 32)
    return { title: error.title, description: message };

  return { title: label("Error"), description: message };
}

export function notifySuccess(message: string) {
  sileo.success({ title: label("Success"), description: message });
}

export function notifyInfo(message: string) {
  sileo.info({ title: label("Info"), description: message });
}

export function notifyWarning(message: string) {
  sileo.warning({ title: label("Warning"), description: message });
}

/** Shows an error or a plain message as error toast */
export function notifyError(error: unknown) {
  sileo.error(typeof error === "string" ? { title: label("Error"), description: error } : errorOptions(error));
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
      loading: { title: label("Loading"), description: messages.loading },
      success: (result) => ({
        title: label("Success"),
        description: typeof messages.success === "function" ? messages.success(result) : messages.success,
      }),
      error: (error) => errorOptions(error),
    });
  } catch {
    return undefined;
  }
}
