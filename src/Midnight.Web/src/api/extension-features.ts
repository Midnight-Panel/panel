import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/auth/AuthContext";
import { api, toQueryString } from "./client";
import type {
  CoinBalance,
  CoinBalanceUpdateRequest,
  CoinFarmStatus,
  CreateTicketRequest,
  ExtensionFeatures,
  PagedQuery,
  PagedResult,
  TicketDetail,
  TicketReplyRequest,
  TicketStatus,
  TicketStatusRequest,
  TicketSummary,
} from "./types";

// Built-in feature extensions: support tickets, coins and the AFK coin farm.
// While an extension is disabled its api answers 404 and its pages are hidden.

export const extensionFeaturesQueryKey = ["extension-features"] as const;
export const coinBalanceQueryKey = ["coins", "balance"] as const;

const disabledFeatures: ExtensionFeatures = {
  tickets: { enabled: false, canCreate: false },
  coins: { enabled: false, currencyName: "Coins" },
  coinFarm: { enabled: false, intervalMinutes: 0, coinsPerInterval: 0, dailyLimit: 0 },
};

/** Which built-in features are enabled, everything is off while loading */
export function useExtensionFeatures() {
  const { user } = useAuth();

  const query = useQuery({
    queryKey: extensionFeaturesQueryKey,
    queryFn: () => api.get<ExtensionFeatures>("/api/extensions/features"),
    enabled: !!user,
    staleTime: 60_000,
  });

  return { features: query.data ?? disabledFeatures, isLoading: query.isLoading };
}

export type FeatureKey = keyof ExtensionFeatures;

function ticketList(url: string, query: PagedQuery, status?: TicketStatus) {
  const params = new URLSearchParams(toQueryString(query));
  if (status) params.set("status", status);
  return api.get<PagedResult<TicketSummary>>(`${url}?${params.toString()}`);
}

export const ticketsApi = {
  list: (query: PagedQuery, status?: TicketStatus) => ticketList("/api/tickets", query, status),
  get: (id: number) => api.get<TicketDetail>(`/api/tickets/${id}`),
  create: (data: CreateTicketRequest) => api.post<TicketDetail>("/api/tickets", data),
  reply: (id: number, message: string) =>
    api.post<TicketDetail>(`/api/tickets/${id}/messages`, { message } satisfies TicketReplyRequest),
  close: (id: number) => api.post<TicketDetail>(`/api/tickets/${id}/close`),
};

export const adminTicketsApi = {
  list: (query: PagedQuery, status?: TicketStatus) => ticketList("/api/admin/tickets", query, status),
  get: (id: number) => api.get<TicketDetail>(`/api/admin/tickets/${id}`),
  reply: (id: number, message: string) =>
    api.post<TicketDetail>(`/api/admin/tickets/${id}/messages`, { message } satisfies TicketReplyRequest),
  setStatus: (id: number, status: TicketStatus) =>
    api.put<TicketDetail>(`/api/admin/tickets/${id}/status`, { status } satisfies TicketStatusRequest),
  delete: (id: number) => api.delete(`/api/admin/tickets/${id}`),
};

export const coinsApi = {
  balance: () => api.get<CoinBalance>("/api/coins"),
};

export const adminCoinsApi = {
  list: (query: PagedQuery) => api.get<PagedResult<CoinBalance>>(`/api/admin/coins?${toQueryString(query)}`),
  update: (userId: number, data: CoinBalanceUpdateRequest) => api.put<CoinBalance>(`/api/admin/coins/${userId}`, data),
};

export const coinFarmApi = {
  status: () => api.get<CoinFarmStatus>("/api/coin-farm"),
  heartbeat: () => api.post<CoinFarmStatus>("/api/coin-farm/heartbeat"),
};
