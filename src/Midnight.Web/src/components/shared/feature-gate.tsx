import { type FeatureKey, useExtensionFeatures } from "@/api/extension-features";
import { useT } from "@/i18n";
import { PluginIcon } from "@/icons";
import type { ReactNode } from "react";
import { EmptyState } from "./empty-state";
import { PageLoader } from "./guards";

/** Shows the page only while the built-in extension is enabled, the api answers 404 otherwise */
export function FeatureGate({ feature, children }: { feature: FeatureKey; children: ReactNode }) {
  const { t } = useT();
  const { features, isLoading } = useExtensionFeatures();

  if (isLoading) return <PageLoader />;

  if (!features[feature].enabled)
    return <EmptyState icon={<PluginIcon />} title={t("Features.DisabledTitle")} description={t("Features.DisabledDescription")} />;

  return <>{children}</>;
}
