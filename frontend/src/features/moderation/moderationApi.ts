import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";
import type {
  DecisionRequest,
  FileReportRequest,
  ModerationAppeal,
  ModerationDecision,
  ModerationFlag,
  ModerationNote,
  ModerationNotice,
  ProtectedName,
  ReportDetail,
  ReportPage,
} from "./moderation.types";

export interface ReportFilters {
  status?: string;
  reason?: string;
  targetType?: string;
  assignee?: string;
  page?: number;
  pageSize?: number;
}

/** Reports, the moderation queue, appeals and creators' notices (risk-areas P5). */
export const moderationApi = createApi({
  reducerPath: "moderationApi",
  baseQuery,
  tagTypes: ["Reports", "Report", "Flags", "Appeals", "ProtectedNames", "Notices"],
  endpoints: (builder) => ({
    fileReport: builder.mutation<void, FileReportRequest>({
      query: (body) => ({ url: "reports", method: "POST", body }),
    }),
    getReports: builder.query<ReportPage, ReportFilters>({
      query: (params) => ({ url: "platform/moderation/reports", params }),
      providesTags: ["Reports"],
    }),
    getReport: builder.query<ReportDetail, string>({
      query: (id) => `platform/moderation/reports/${id}`,
      providesTags: (_r, _e, id) => [{ type: "Report", id }],
    }),
    assignReport: builder.mutation<void, { id: string; unassign?: boolean }>({
      query: ({ id, unassign }) => ({ url: `platform/moderation/reports/${id}/assign`, method: "POST", body: { unassign: !!unassign } }),
      invalidatesTags: (_r, _e, { id }) => ["Reports", { type: "Report", id }],
    }),
    addNote: builder.mutation<ModerationNote, { id: string; text: string }>({
      query: ({ id, text }) => ({ url: `platform/moderation/reports/${id}/notes`, method: "POST", body: { text } }),
      invalidatesTags: (_r, _e, { id }) => [{ type: "Report", id }],
    }),
    decideOnReport: builder.mutation<ModerationDecision, { id: string; body: DecisionRequest }>({
      query: ({ id, body }) => ({ url: `platform/moderation/reports/${id}/decisions`, method: "POST", body }),
      invalidatesTags: (_r, _e, { id }) => ["Reports", "Flags", { type: "Report", id }],
    }),
    getFlags: builder.query<ModerationFlag[], string | undefined>({
      query: (status) => ({ url: "platform/moderation/flags", params: status ? { status } : {} }),
      providesTags: ["Flags"],
    }),
    resolveFlag: builder.mutation<void, string>({
      query: (id) => ({ url: `platform/moderation/flags/${id}/resolve`, method: "POST" }),
      invalidatesTags: ["Flags"],
    }),
    getAppeals: builder.query<ModerationAppeal[], string | undefined>({
      query: (status) => ({ url: "platform/moderation/appeals", params: status ? { status } : {} }),
      providesTags: ["Appeals"],
    }),
    decideAppeal: builder.mutation<ModerationAppeal, { id: string; upheld: boolean; outcomeNote?: string }>({
      query: ({ id, upheld, outcomeNote }) => ({ url: `platform/moderation/appeals/${id}/decide`, method: "POST", body: { upheld, outcomeNote } }),
      invalidatesTags: ["Appeals"],
    }),
    getProtectedNames: builder.query<ProtectedName[], void>({
      query: () => "platform/moderation/protected-names",
      providesTags: ["ProtectedNames"],
    }),
    addProtectedName: builder.mutation<ProtectedName, string>({
      query: (displayName) => ({ url: "platform/moderation/protected-names", method: "POST", body: { displayName } }),
      invalidatesTags: ["ProtectedNames", "Flags"],
    }),
    removeProtectedName: builder.mutation<void, string>({
      query: (id) => ({ url: `platform/moderation/protected-names/${id}`, method: "DELETE" }),
      invalidatesTags: ["ProtectedNames"],
    }),
    getMyNotices: builder.query<ModerationNotice[], void>({
      query: () => "creator/moderation",
      providesTags: ["Notices"],
    }),
    submitAppeal: builder.mutation<ModerationNotice, { decisionId: string; appealText: string }>({
      query: ({ decisionId, appealText }) => ({ url: `creator/moderation/${decisionId}/appeal`, method: "POST", body: { appealText } }),
      invalidatesTags: ["Notices"],
    }),
  }),
});

export const {
  useFileReportMutation,
  useGetReportsQuery,
  useGetReportQuery,
  useAssignReportMutation,
  useAddNoteMutation,
  useDecideOnReportMutation,
  useGetFlagsQuery,
  useResolveFlagMutation,
  useGetAppealsQuery,
  useDecideAppealMutation,
  useGetProtectedNamesQuery,
  useAddProtectedNameMutation,
  useRemoveProtectedNameMutation,
  useGetMyNoticesQuery,
  useSubmitAppealMutation,
} = moderationApi;
