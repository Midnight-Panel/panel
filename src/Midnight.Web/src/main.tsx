import { AuthProvider } from "@/auth/AuthContext";
import { TooltipProvider } from "@/components/ui/tooltip";
import { ThemeProvider, useTheme } from "@/contexts/theme-context";
import { I18nProvider } from "@/i18n";
import { BrandingProvider } from "@/contexts/BrandingContext";
import { ConfirmProvider } from "@/lib/confirm";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { HelmetProvider } from "react-helmet-async";
import { BrowserRouter } from "react-router";
import { Toaster } from "sileo";
import App from "./App.tsx";
import "./index.css";
import { MaintenanceOverlay } from "@/components/shared/maintenance-overlay";

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: 1, refetchOnWindowFocus: false, staleTime: 5_000 } },
});

/**
 * Sileo toasts, see lib/notify.ts. Always a dark pill: Sileo's own "dark" theme draws a light pill on dark pages,
 * which glares in the panel. In dark mode the pill is a bit lighter than the page so it stands out.
 */
function ThemedToaster() {
  const { theme } = useTheme();
  return (
    <Toaster
      theme="light"
      position="bottom-right"
      offset={{ bottom: 20, right: 20 }}
      options={{
        fill: theme === "dark" ? "#232327" : "#18181b",
        styles: { description: "text-white/70!" },
      }}
    />
  );
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <BrowserRouter>
      <ThemeProvider>
        <HelmetProvider>
          <I18nProvider>
            <BrandingProvider>
              <QueryClientProvider client={queryClient}>
                <TooltipProvider>
                  <AuthProvider>
                    <ConfirmProvider>
                      <App />
                    </ConfirmProvider>
                  </AuthProvider>
                </TooltipProvider>
              </QueryClientProvider>
              <ThemedToaster />
              <MaintenanceOverlay />
            </BrandingProvider>
          </I18nProvider>
        </HelmetProvider>
      </ThemeProvider>
    </BrowserRouter>
  </StrictMode>,
);
