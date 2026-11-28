import { configureStore, combineReducers } from "@reduxjs/toolkit";
import type { UnknownAction } from "@reduxjs/toolkit";
import { authApi } from "@/features/auth/authApi";
import { accountApi } from "@/features/account/accountApi";
import { tracksApi } from "@/features/tracks/tracksApi";
import { playsApi } from "@/features/plays/playsApi";
import { seoApi } from "@/features/seo/seoApi";
import { audioCostApi } from "@/features/platform/audioCostApi";
import authReducer, { logout, setCredentials } from "@/features/auth/authSlice";
import uiReducer from "@/features/ui/uiSlice";
import notificationsReducer from "@/features/notifications/notificationsSlice";
import { artistsApi } from "@/features/artists/artistsApi";
import { filesApi } from "@/shared/api/filesApi";
import { billingApi } from "@/features/billing/billingApi";
import { promoCodesApi } from "@/features/promo-codes/promoCodesApi";
import { notificationsApi } from "@/features/notifications/notificationsApi";
import { publicApi }          from "@/features/public";
import { savedImagesApi }     from "@/features/public/savedImagesApi";
import { platformApi } from "@/features/platform/platformApi";
import { feedbackApi } from "@/features/feedback/feedbackApi";
import { reviewsApi } from "@/features/reviews/reviewsApi";
import { helpApi } from "@/features/help/helpApi";
import { onboardingApi } from "@/features/help/onboardingApi";
import { socialApi } from "@/features/social/socialApi";
import { moderationApi } from "@/features/moderation/moderationApi";

const appReducer = combineReducers({
  auth:          authReducer,
  ui:            uiReducer,
  notifications: notificationsReducer,
  [authApi.reducerPath]:           authApi.reducer,
  [accountApi.reducerPath]:        accountApi.reducer,
  [tracksApi.reducerPath]:         tracksApi.reducer,
  [playsApi.reducerPath]:          playsApi.reducer,
  [seoApi.reducerPath]:            seoApi.reducer,
  [audioCostApi.reducerPath]:      audioCostApi.reducer,
  [artistsApi.reducerPath]:        artistsApi.reducer,
  [filesApi.reducerPath]:          filesApi.reducer,
  [billingApi.reducerPath]:        billingApi.reducer,
  [promoCodesApi.reducerPath]:     promoCodesApi.reducer,
  [notificationsApi.reducerPath]:  notificationsApi.reducer,
  [publicApi.reducerPath]:         publicApi.reducer,
  [savedImagesApi.reducerPath]:    savedImagesApi.reducer,
  [platformApi.reducerPath]:       platformApi.reducer,
  [feedbackApi.reducerPath]:       feedbackApi.reducer,
  [reviewsApi.reducerPath]:        reviewsApi.reducer,
  [helpApi.reducerPath]:           helpApi.reducer,
  [onboardingApi.reducerPath]:     onboardingApi.reducer,
  [socialApi.reducerPath]:         socialApi.reducer,
  [moderationApi.reducerPath]:     moderationApi.reducer,
});

type AppState = ReturnType<typeof appReducer>;

// Passing undefined to every slice on logout resets all RTK Query caches,
// preventing stale data from one user's session leaking into the next.
function rootReducer(state: AppState | undefined, action: UnknownAction): AppState {
  if (action.type === logout.type) {
    return appReducer(undefined, action);
  }

  const prevUserId = state?.auth.user?.id;
  const nextState  = appReducer(state, action);

  // Signing in as a different account without a full page reload: none of the RTK Query cache keys include the
  // user, so every cached response is stale for the new account. Reset everything except auth/ui/notifications and
  // publicApi (public data is keyed by slug). The template keyed this on the active studio (tenantId); SynthCrate
  // has no tenant (P2), so the account is the boundary.
  if (
    action.type === setCredentials.type &&
    prevUserId !== undefined &&
    prevUserId !== nextState.auth.user?.id
  ) {
    const freshState = appReducer(undefined, action);
    return {
      ...freshState,
      auth:          nextState.auth,
      ui:            nextState.ui,
      notifications: nextState.notifications,
      publicApi:     nextState.publicApi,
    };
  }

  return nextState;
}

export const store = configureStore({
  reducer: rootReducer,
  middleware: (getDefault) =>
    getDefault().concat(
      authApi.middleware,
      accountApi.middleware,
      tracksApi.middleware,
      playsApi.middleware,
      seoApi.middleware,
      audioCostApi.middleware,
      artistsApi.middleware,
      filesApi.middleware,
      billingApi.middleware,
      promoCodesApi.middleware,
      notificationsApi.middleware,
      publicApi.middleware,
      savedImagesApi.middleware,
      platformApi.middleware,
      feedbackApi.middleware,
      reviewsApi.middleware,
      helpApi.middleware,
      onboardingApi.middleware,
      socialApi.middleware,
      moderationApi.middleware,
    ),
});

export type RootState = ReturnType<typeof store.getState>;
export type AppDispatch = typeof store.dispatch;
