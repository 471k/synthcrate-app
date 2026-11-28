import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

/** Deleting your own account re-confirms your password (POST /api/v1/account/delete). */
export interface DeleteMyAccountRequest {
  password: string;
}

export const accountApi = createApi({
  reducerPath: "accountApi",
  baseQuery,
  endpoints: (builder) => ({
    deleteMyAccount: builder.mutation<void, DeleteMyAccountRequest>({
      query: (body) => ({ url: "account/delete", method: "POST", body }),
    }),
  }),
});

export const { useDeleteMyAccountMutation } = accountApi;
