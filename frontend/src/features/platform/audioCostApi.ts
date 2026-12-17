import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

/** Audio cost estimates (risk-areas P7): the scenario estimator, metering from real rows, and the budget status. */
export interface AudioCostScenario {
  trackCount: number;
  averageOriginalMb: number;
  renditionKbps: string;
  averageTrackSeconds: number;
  monthlyPlays: number;
  listenFraction: number;
  cacheHitRatio: number;
  segmentSeconds: number;
  infrequentAccessShare: number;
  newTracksPerMonth: number;
  infrequentAccessRetrievalGb: number;
  transcodeRealtimeFactor: number;
}

export interface AudioCostRateCard {
  storageUsdPerGbMonth: number;
  infrequentAccessUsdPerGbMonth: number;
  infrequentAccessRetrievalUsdPerGb: number;
  classAUsdPerMillion: number;
  classBUsdPerMillion: number;
  egressUsdPerGb: number;
  freeStorageGbMonth: number;
  freeClassA: number;
  freeClassB: number;
  ratesVerifiedOn: string;
  ratesSource: string;
}

export interface AudioCostLine {
  item: string;
  quantity: number;
  unit: string;
  billableQuantity: number;
  costUsd: number;
  formula: string;
}

export interface AudioCostEstimate {
  inputs: Record<string, number>;
  lines: AudioCostLine[];
  totalUsd: number;
  transcodingMinutes: number;
  transcodingNote: string;
  rates: AudioCostRateCard;
}

export interface AudioCostMetering {
  totalStoredBytes: number;
  originalBytes: number;
  renditionBytes: number;
  previewBytes: number;
  tracksWithAudio: number;
  topCreators: { artistId: string; creatorName: string; storedBytes: number; tracks: number }[];
  qualifiedPlaysThisMonth: number;
  estimatedBytesServedThisMonth: number;
  servedNote: string;
  /**
   * PD140: tracks with a preview clip; previews are the only audio streamed today. Optional (D60): the frontend and the
   * API deploy separately, so an API from before the preview worker answers without these three.
   */
  tracksWithPreview?: number;
  averagePreviewBytes?: number;
  /** The full-track rendition assumption, kept separate: nothing full-length is served yet. */
  averageFullTrackBytes?: number;
}

export interface AudioCostStatus {
  monthToDateEstimateUsd: number | null;
  monthlyBudgetUsd: number | null;
  alertThresholdPercent: number;
  alert: boolean;
  computedAt: string | null;
}

export const audioCostApi = createApi({
  reducerPath: "audioCostApi",
  baseQuery,
  endpoints: (builder) => ({
    getAudioCostEstimate: builder.query<AudioCostEstimate, AudioCostScenario>({
      query: (scenario) => ({ url: "platform/audio-cost/estimate", params: scenario }),
    }),
    getAudioCostMetering: builder.query<AudioCostMetering, void>({
      query: () => "platform/audio-cost/metering",
    }),
    getAudioCostStatus: builder.query<AudioCostStatus, void>({
      query: () => "platform/audio-cost/status",
    }),
  }),
});

export const { useLazyGetAudioCostEstimateQuery, useGetAudioCostMeteringQuery, useGetAudioCostStatusQuery } = audioCostApi;
