import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, act, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";

import { ReviewSection } from "@/features/public/components/ReviewSection";
import type { ReviewListResponse, ReviewResponse } from "@/features/public/publicApi";
import { toast } from "sonner";

// Only portfolio-image reviews can be written now: studio and artist reviews needed a completed appointment,
// and appointments went with the tattoo domain (extraction, 2026-11-25). The artist list, its
// server-side summary and owner replies remain (studio reviews went with the studio pages, Phi 2026-11-25).

// ── Mocks ──────────────────────────────────────────────────────────────────────

const mockCreatePortfolioImageReview = vi.fn();
const mockRespondToReview            = vi.fn();

// The list the artist query returns; the summary defaults to "no reviews" unless a test sets one, so it
// is never derived from the list here either.
const mockArtistReviewsResult = {
  data: [] as ReviewResponse[],
  isLoading: false,
  averageRating: null as number | null,
  reviewCount: 0,
};
const EMPTY_LIST: ReviewListResponse = { reviews: [], averageRating: null, reviewCount: 0 };

vi.mock("@/features/public/publicApi", () => ({
  useGetArtistReviewsQuery:                () => ({
    isLoading: mockArtistReviewsResult.isLoading,
    data: {
      reviews:       mockArtistReviewsResult.data,
      averageRating: mockArtistReviewsResult.averageRating,
      reviewCount:   mockArtistReviewsResult.reviewCount,
    } satisfies ReviewListResponse,
  }),
  useGetPortfolioImageReviewsQuery:        () => ({ data: EMPTY_LIST, isLoading: false }),
  useCreatePortfolioImageReviewMutation: () => [mockCreatePortfolioImageReview, { isLoading: false }],
}));

vi.mock("@/features/reviews/reviewsApi", () => ({
  useRespondToReviewMutation: () => [mockRespondToReview, { isLoading: false }],
}));

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

// ── Helpers ────────────────────────────────────────────────────────────────────

function renderSection(
  token:   string | null = "test-token",
  target:  "artist" | "tattoo" = "artist",
  imageId?: string,
  canRespond?: boolean,
) {
  render(
    <MemoryRouter>
      <ReviewSection slug="maria-silva" target={target} token={token} imageId={imageId} canRespond={canRespond} />
    </MemoryRouter>,
  );
}

/** The one target that still has a write form. */
function renderImageSection(token: string | null = "test-token") {
  renderSection(token, "tattoo", "img-001");
}

function fillAndSubmit(stars: number, body: string) {
  fireEvent.click(screen.getAllByRole("radio", { name: /rate \d of 5/i })[stars - 1]);
  fireEvent.change(screen.getByRole("textbox", { name: /write a review/i }), { target: { value: body } });
  return act(async () => {
    fireEvent.click(screen.getByRole("button", { name: /post review/i }));
  });
}

const REVIEW: ReviewResponse = {
  id: "r-1", authorName: "Ana Costa", rating: 5, body: "Fantastic work",
  createdAt: "2026-06-01T00:00:00Z", isVerifiedBooking: true, ownerResponse: null, ownerResponseAt: null,
};

// ── Tests ──────────────────────────────────────────────────────────────────────

beforeEach(() => {
  vi.clearAllMocks();
  mockArtistReviewsResult.data = [];
  mockArtistReviewsResult.isLoading = false;
  mockArtistReviewsResult.averageRating = null;
  mockArtistReviewsResult.reviewCount = 0;
});

describe("ReviewSection — heading", () => {
  it("renders Reviews heading with text-base font-semibold", () => {
    renderSection();
    const heading = screen.getByRole("heading", { name: /reviews/i });
    expect(heading).toBeInTheDocument();
    expect(heading.classList.contains("text-base")).toBe(true);
    expect(heading.classList.contains("font-semibold")).toBe(true);
  });
});

describe("ReviewSection — which targets can be written", () => {
  it("offers no write form on an artist's reviews", () => {
    renderSection("test-token", "artist");
    expect(screen.queryByRole("textbox", { name: /write a review/i })).not.toBeInTheDocument();
  });

  it("offers the form on a portfolio image when authenticated", () => {
    renderImageSection();
    expect(screen.getByRole("textbox", { name: /write a review/i })).toBeInTheDocument();
  });

  it("offers no form on a portfolio image without an image id", () => {
    renderSection("test-token", "tattoo");
    expect(screen.queryByRole("textbox", { name: /write a review/i })).not.toBeInTheDocument();
  });
});

describe("ReviewSection — success auto-dismiss", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    mockCreatePortfolioImageReview.mockReturnValue({ unwrap: () => Promise.resolve() });
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  async function submitReview() {
    renderImageSection();
    await fillAndSubmit(5, "Excellent work, highly recommend!");
  }

  it("renders success message with role='status' after submission", async () => {
    await submitReview();
    const status = screen.getByRole("status");
    expect(status).toBeInTheDocument();
    expect(status).toHaveTextContent(/review submitted/i);
  });

  it("success message disappears after 4 seconds", async () => {
    await submitReview();
    expect(screen.getByRole("status")).toBeInTheDocument();

    act(() => {
      vi.advanceTimersByTime(4001);
    });

    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });

  it("success message uses muted green styling, not vivid green on black", async () => {
    await submitReview();
    const status = screen.getByRole("status");
    expect(status.tagName).toBe("DIV");
    expect(status.className).toContain("green-950");
  });
});

describe("ReviewSection — unauthenticated gate", () => {
  it("shows sign-in gate instead of form when unauthenticated", () => {
    renderImageSection(null);
    expect(screen.getByText(/sign in to review this image/i)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /sign in to leave a review/i })).toBeInTheDocument();
    expect(screen.queryByRole("textbox", { name: /write a review/i })).not.toBeInTheDocument();
  });

  it("shows the form when authenticated", () => {
    renderImageSection("test-token");
    expect(screen.getByRole("textbox", { name: /write a review/i })).toBeInTheDocument();
    expect(screen.queryByText(/sign in to review this image/i)).not.toBeInTheDocument();
  });
});

describe("ReviewSection — submission", () => {
  it("calls createPortfolioImageReview with the image, rating and trimmed body", async () => {
    mockCreatePortfolioImageReview.mockReturnValue({ unwrap: () => Promise.resolve() });
    renderImageSection();
    await fillAndSubmit(4, "  Beautiful work on this one!  ");

    expect(mockCreatePortfolioImageReview).toHaveBeenCalledWith({
      imageId: "img-001",
      rating: 4,
      body: "Beautiful work on this one!",
    });
  });

  it("refuses a body under 10 characters without calling the server", async () => {
    renderImageSection();
    await fillAndSubmit(4, "Too short");
    expect(await screen.findByRole("alert")).toHaveTextContent(/at least 10 characters/i);
    expect(mockCreatePortfolioImageReview).not.toHaveBeenCalled();
  });

  it("maps a 409 conflict to an already-reviewed message", async () => {
    mockCreatePortfolioImageReview.mockReturnValue({ unwrap: () => Promise.reject({ status: 409 }) });
    renderImageSection();
    await fillAndSubmit(5, "Trying to review twice here");
    expect(await screen.findByRole("alert")).toHaveTextContent(/already reviewed this image/i);
  });

  it("maps any other failure to a retry message", async () => {
    mockCreatePortfolioImageReview.mockReturnValue({ unwrap: () => Promise.reject({ status: 500 }) });
    renderImageSection();
    await fillAndSubmit(5, "The server is having a bad day");
    expect(await screen.findByRole("alert")).toHaveTextContent(/failed to submit review/i);
  });
});

describe("ReviewSection — Post Review button state", () => {
  it("'Post Review' button is disabled when rating is 0", () => {
    renderImageSection();
    expect(screen.getByRole("button", { name: /post review/i })).toBeDisabled();
  });

  it("'Post Review' button enables after selecting a star", async () => {
    const user = userEvent.setup();
    renderImageSection();
    const btn = screen.getByRole("button", { name: /post review/i });
    expect(btn).toBeDisabled();
    await user.click(screen.getByRole("radio", { name: /rate 3 of 5/i }));
    expect(btn).not.toBeDisabled();
  });

  it("pressing Enter in textarea without a rating shows an error and does not submit", async () => {
    const user = userEvent.setup();
    renderImageSection();
    await user.type(screen.getByRole("textbox", { name: /write a review/i }), "This is a long enough review body");
    await user.keyboard("{Enter}");
    expect(await screen.findByRole("alert")).toHaveTextContent(/please select a star rating/i);
    expect(mockCreatePortfolioImageReview).not.toHaveBeenCalled();
  });
});

describe("ReviewSection — rating summary", () => {
  it("shows the server's average and count, not a mean of the reviews it lists", () => {
    // The list holds only the newest 50; here one 5-star review, while the server's summary covers 51
    // reviews averaging 4.9. A client-side mean would print 5.0 and "1 review".
    mockArtistReviewsResult.data = [REVIEW];
    mockArtistReviewsResult.averageRating = 4.9;
    mockArtistReviewsResult.reviewCount = 51;
    renderSection();

    expect(screen.getByText("4.9")).toBeInTheDocument();
    expect(screen.getByText(/51 reviews/)).toBeInTheDocument();
    expect(screen.queryByText("5.0")).not.toBeInTheDocument();
  });

  it("prints the server's 4.3 for ratings 4, 4, 4, 5, the number the studio page shows", () => {
    mockArtistReviewsResult.data = [4, 4, 4, 5].map((rating, i) => ({ ...REVIEW, id: `r-${i}`, rating }));
    mockArtistReviewsResult.averageRating = 4.3;
    mockArtistReviewsResult.reviewCount = 4;
    renderSection();

    expect(screen.getByText("4.3")).toBeInTheDocument();
    expect(screen.getByText(/4 reviews/)).toBeInTheDocument();
  });

  it("shows no summary when the server says there are no reviews", () => {
    renderSection();
    expect(screen.getByText(/no reviews yet/i)).toBeInTheDocument();
    expect(screen.queryByText(/· \d+ review/)).not.toBeInTheDocument();
  });
});

describe("ReviewSection — Verified client badge", () => {
  it("shows 'Verified client' badge when isVerifiedBooking is true", () => {
    mockArtistReviewsResult.data = [REVIEW];
    renderSection();
    expect(screen.getByText(/verified client/i)).toBeInTheDocument();
  });
});

describe("ReviewSection — form DOM order", () => {
  it("the write form appears after the review list in DOM order", () => {
    renderImageSection();
    const section = screen.getByRole("region", { name: /reviews/i });
    const children = Array.from(section.children);
    const headingIdx = children.findIndex((el) => el.querySelector("[id='reviews-heading']") !== null);
    const listIdx = children.findIndex((el) => el.textContent?.includes("No reviews yet."));
    const formIdx = children.findIndex((el) => el.querySelector("[aria-label='Write a review']") !== null);
    expect(listIdx).toBeGreaterThan(headingIdx);
    expect(formIdx).toBeGreaterThan(listIdx);
  });
});

describe("ReviewSection — owner reply", () => {
  beforeEach(() => {
    mockArtistReviewsResult.data = [REVIEW];
  });

  it("submitting a reply shows a success toast and collapses the form", async () => {
    mockRespondToReview.mockReturnValue({ unwrap: () => Promise.resolve() });
    const user = userEvent.setup();
    renderSection("test-token", "artist", undefined, true);

    await user.click(screen.getByRole("button", { name: /^reply$/i }));
    await user.type(screen.getByLabelText(/write a reply/i), "Thank you!");
    await user.click(screen.getByRole("button", { name: /post reply/i }));

    await waitFor(() => expect(mockRespondToReview).toHaveBeenCalledWith({
      reviewId: "r-1", response: "Thank you!",
    }));
    await waitFor(() => expect(toast.success).toHaveBeenCalledWith("Reply posted."));
    expect(screen.queryByLabelText(/write a reply/i)).not.toBeInTheDocument();
  });

  it("a failed reply submission shows an error toast, not a silent no-op", async () => {
    mockRespondToReview.mockReturnValue({ unwrap: () => Promise.reject(new Error("fail")) });
    const user = userEvent.setup();
    renderSection("test-token", "artist", undefined, true);

    await user.click(screen.getByRole("button", { name: /^reply$/i }));
    await user.type(screen.getByLabelText(/write a reply/i), "Thank you!");
    await user.click(screen.getByRole("button", { name: /post reply/i }));

    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("Failed to post reply."));
    expect(toast.success).not.toHaveBeenCalled();
    // Form stays open — a failed reply must not silently discard the draft.
    expect(screen.getByLabelText(/write a reply/i)).toBeInTheDocument();
  });
});
