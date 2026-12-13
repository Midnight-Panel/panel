import { ApiError } from "@/api/client";
import { coinBalanceQueryKey, coinFarmApi, extensionFeaturesQueryKey } from "@/api/extension-features";
import type { CoinBalance, CoinFarmStatus } from "@/api/types";
import { FeatureGate } from "@/components/shared/feature-gate";
import { PageLoader } from "@/components/shared/guards";
import { MetricCard } from "@/components/shared/metric-card";
import { PageHeader } from "@/components/shared/page-header";
import { Progress } from "@/components/ui/progress-bar";
import { useT } from "@/i18n";
import { ClockIcon, DollarIcon, HourglassIcon, TargetIcon } from "@/icons";
import { notifySuccess } from "@/lib/notify";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";

function formatRemaining(ms: number) {
  const total = Math.max(0, Math.ceil(ms / 1000));
  const minutes = Math.floor(total / 60);
  const seconds = total % 60;
  return `${minutes}:${seconds.toString().padStart(2, "0")}`;
}

/**
 * The page only sends heartbeats while it is open. The server decides about every credit, the countdown here is
 * only a display (based on the server time, so a wrong local clock doesn't matter).
 */
function CoinFarm() {
  const { t } = useT();
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<CoinFarmStatus | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [clockOffset, setClockOffset] = useState(0);
  const [now, setNow] = useState(() => Date.now());
  const busy = useRef(false);

  useEffect(() => {
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;

    const beat = async () => {
      if (busy.current) return;
      busy.current = true;

      let delaySeconds = 30;
      try {
        const next = await coinFarmApi.heartbeat();
        if (cancelled) return;

        setStatus(next);
        setError(null);
        setClockOffset(Date.parse(next.serverTime) - Date.now());
        delaySeconds = next.heartbeatSeconds;

        queryClient.setQueryData<CoinBalance>(coinBalanceQueryKey, (old) => (old ? { ...old, balance: next.balance } : old));
        if (next.credited > 0) notifySuccess(t("CoinFarm.Credited", next.credited.toLocaleString(), next.currencyName));
      } catch (err) {
        if (cancelled) return;

        // Disabled in the meantime: the navigation and this page update with the features
        if (err instanceof ApiError && err.status === 404) {
          await queryClient.invalidateQueries({ queryKey: extensionFeaturesQueryKey });
          return;
        }

        setError(err instanceof Error ? err.message : String(err));
      } finally {
        busy.current = false;
      }

      if (!cancelled) timer = setTimeout(beat, delaySeconds * 1000);
    };

    void beat();

    return () => {
      cancelled = true;
      if (timer) clearTimeout(timer);
    };
  }, [queryClient, t]);

  useEffect(() => {
    const tick = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(tick);
  }, []);

  if (!status) return error ? <p className="text-sm text-red-500">{error}</p> : <PageLoader />;

  const intervalMs = status.intervalMinutes * 60_000;
  const serverNow = now + clockOffset;
  const nextAt = status.nextCreditAt ? Date.parse(status.nextCreditAt) : null;
  const remaining = nextAt !== null ? Math.max(0, nextAt - serverNow) : 0;
  const progress = nextAt !== null ? Math.min(100, Math.max(0, ((intervalMs - remaining) / intervalMs) * 100)) : 100;
  const limitReached = nextAt === null;

  return (
    <>
      <PageHeader
        icon={<HourglassIcon />}
        title={t("Nav.CoinFarm")}
        description={t("CoinFarm.Description", status.coinsPerInterval.toLocaleString(), status.currencyName, status.intervalMinutes)}
      />

      <div className="grid gap-4 md:grid-cols-3">
        <MetricCard icon={<DollarIcon />} title={t("Coins.Balance")} value={`${status.balance.toLocaleString()} ${status.currencyName}`} />
        <MetricCard
          icon={<TargetIcon />}
          title={t("CoinFarm.EarnedToday")}
          value={
            status.dailyLimit > 0
              ? `${status.earnedToday.toLocaleString()} / ${status.dailyLimit.toLocaleString()}`
              : status.earnedToday.toLocaleString()
          }
        />
        <MetricCard
          icon={<ClockIcon />}
          title={t("CoinFarm.NextCredit")}
          value={limitReached ? t("CoinFarm.LimitReached") : formatRemaining(remaining)}
        />
      </div>

      <div className="mt-6 space-y-3 rounded-2xl border border-gray-200 bg-white p-5 sm:p-6 dark:border-gray-800 dark:bg-white/[0.02]">
        <Progress value={progress} />
        <p className="text-sm text-gray-500 dark:text-gray-400">
          {limitReached ? t("CoinFarm.LimitReachedHint") : t("CoinFarm.KeepOpen")}
        </p>
        {error && <p className="text-sm text-red-500">{error}</p>}
      </div>
    </>
  );
}

export default function CoinFarmPage() {
  return (
    <FeatureGate feature="coinFarm">
      <CoinFarm />
    </FeatureGate>
  );
}
