import type { FeatureKey } from "@/api/extension-features";
import React from "react";

export type MenuType = "main" | "server" | "admin";

export interface SubItem {
  /** Translation key */
  key: string;
  path: string;
  permission?: string;
  /** Only shown while this built-in extension is enabled */
  feature?: FeatureKey;
}

export interface NavItem {
  /** Translation key */
  key: string;
  icon: React.ReactNode;
  path?: string;
  /** Only shown with this permission */
  permission?: string;
  /** Only shown while this built-in extension is enabled */
  feature?: FeatureKey;
  /** Path prefixes that also mark this item as active */
  matchPrefix?: string;
  subItems?: SubItem[];
}
