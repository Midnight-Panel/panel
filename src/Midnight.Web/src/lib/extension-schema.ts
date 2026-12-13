/** Readable labels ("title") of the config keys from an extension's JSON schema, keyed by config key */
export function getSchemaTitles(schemaJson?: string | null): Record<string, string> {
  if (!schemaJson) return {};

  try {
    const schema = JSON.parse(schemaJson) as { properties?: Record<string, { title?: unknown }> };
    const titles: Record<string, string> = {};

    for (const [key, property] of Object.entries(schema.properties ?? {})) {
      if (typeof property?.title === "string" && property.title.trim()) titles[key] = property.title;
    }

    return titles;
  } catch {
    return {};
  }
}
