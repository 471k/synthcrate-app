import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { toast } from "sonner";
import {
  ArrowLeft,
  Calendar,
  ExternalLink,
  Loader2,
  Mail,
  Pencil,
} from "lucide-react";
import { Avatar, AvatarFallback, AvatarImage } from "@/shared/components/ui/avatar";
import { Button } from "@/shared/components/ui/button";
import { Card, CardContent } from "@/shared/components/ui/card";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { Textarea } from "@/shared/components/ui/textarea";
import { Skeleton } from "@/shared/components/ui/skeleton";
import { SubscriptionGatedButton } from "@/shared/components/SubscriptionGatedButton";
import {
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
} from "@/shared/components/ui/tabs";
import { cn } from "@/shared/utils/cn";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { usePermission } from "@/shared/hooks/usePermission";
import { Role } from "@/shared/types/roles";
import { useAppSelector } from "@/app/hooks";
import {
  useGetArtistByIdQuery,
  useUpdateArtistMutation,
} from "../artistsApi";
import { ArtistSocialTab } from "./ArtistSocialTab";
import { ProfileImageEditor } from "./ProfileImageEditor";
import { SuspendedCreatorBanner } from "./SuspendedCreatorBanner";
import { suspendedButtonProps } from "../suspendedCreator";
import { useCreatorSuspended } from "../hooks/useCreatorSuspended";
import { SITE_URL } from "@/shared/constants/legalEntity";

const BIO_MAX_LENGTH = 2000;

// Mirrors UpdateArtistValidator (D16 P2): up to 2,000 characters, plain text with line breaks.
// eslint-disable-next-line no-control-regex
const BIO_CONTROL_CHARACTERS = /[\u0000-\u0009\u000B\u000C\u000E-\u001F\u007F-\u009F]/;

const editSchema = z.object({
  firstName:  z.string().min(1, "First name is required"),
  lastName:   z.string().min(1, "Last name is required"),
  email:      z.string().email("Invalid email"),
  slug:       z.string().regex(/^[a-z0-9]+(?:-[a-z0-9]+)*$/, "Lowercase letters, numbers, hyphens only").optional().or(z.literal("")),
  bio:        z.string()
    .max(BIO_MAX_LENGTH, "Your bio can be up to 2,000 characters.")
    .refine((v) => !BIO_CONTROL_CHARACTERS.test(v), "Your bio can contain text and line breaks only."),
});

type EditFormValues = z.infer<typeof editSchema>;

function getInitials(firstName: string, lastName: string): string {
  return `${firstName[0] ?? ""}${lastName[0] ?? ""}`.toUpperCase();
}

function formatDate(iso: string): string {
  return new Date(iso).toLocaleDateString("en-GB", {
    day: "numeric",
    month: "short",
    year: "numeric",
  });
}

// The template also had Availability, Bookings and Designs tabs; they went with the tattoo domain in the
// extraction (2026-11-25), and the Portfolio tab with the template portfolio (UX5, 2026-11-28): ?tab=portfolio now
// falls back to Profile.
const VALID_TABS = ["profile", "social"] as const;
type ArtistDetailTab = (typeof VALID_TABS)[number];

function isValidTab(value: string | null): value is ArtistDetailTab {
  return value !== null && (VALID_TABS as readonly string[]).includes(value);
}

export function ArtistDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  // An admin may manage any creator's profile; anyone else only their own. The server's OwnershipGuard answers 404
  // to everyone else (P2), so the template's "label manager manages every artist" would only show controls that fail.
  const isAdmin = usePermission(Role.Admin);
  const isArtistRole = usePermission(Role.Creator);
  const currentUserId = useAppSelector((s) => s.auth.user?.id);

  const { data: artist, isLoading, isError } = useGetArtistByIdQuery(id!);

  const isOwnProfile = isArtistRole && artist?.userId != null && artist.userId === currentUserId;
  // SF4 (D29): the owner's own profile turns read-only while they are suspended; an admin acting on it isn't affected.
  const suspended = useCreatorSuspended({ skip: !isOwnProfile }) && isOwnProfile;

  useDocumentMeta({
    title: artist
      ? isOwnProfile
        ? `${artist.firstName} ${artist.lastName} — SynthCrate`
        : `${artist.firstName} ${artist.lastName} — Creators — SynthCrate`
      : "Creators — SynthCrate",
    canonical: `/artists/${id ?? ""}`,
  });

  const [updateArtist, { isLoading: isSaving }] = useUpdateArtistMutation();

  const [isEditing,  setIsEditing]  = useState(false);


  const rawTab = searchParams.get("tab");
  const activeTab: ArtistDetailTab = isValidTab(rawTab) ? rawTab : "profile";
  const tabListRef = useRef<HTMLDivElement>(null);

  function handleTabChange(next: string): void {
    const params = new URLSearchParams(searchParams);
    params.set("tab", next);
    setSearchParams(params, { replace: true });
  }

  // OAuth-redirect landing: toast the outcome once, switch to the Social tab, and strip the
  // one-shot params so a refresh doesn't re-toast. Deliberately runs only for the params
  // present on first mount, not when the user later navigates tabs normally. (The template's separate Instagram
  // connection went with the Instagram sync.)
  useEffect(() => {
    const social = searchParams.get("social");
    const platform = searchParams.get("platform");

    if (social === null) return;

    if (social === "connected") toast.success(`${platform ?? "Account"} connected successfully!`);
    if (social === "error")     toast.error(`${platform ?? "Account"} connection failed. Please try again.`);
    if (social === "denied")    toast.info(`${platform ?? "Account"} connection cancelled.`);

    const params = new URLSearchParams(searchParams);
    params.set("tab", "social");
    params.delete("social");
    params.delete("platform");
    setSearchParams(params, { replace: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Keep the active tab in view when the strip scrolls horizontally on narrow screens.
  useEffect(() => {
    const active = tabListRef.current?.querySelector<HTMLElement>('[role="tab"][data-state="active"]');
    active?.scrollIntoView?.({ inline: "center", block: "nearest", behavior: "smooth" });
  }, [activeTab]);

  const {
    register,
    handleSubmit,
    formState: { errors },
    reset,
    control,
  } = useForm<EditFormValues>({
    resolver: zodResolver(editSchema),
  });
  const bioLength = (useWatch({ control, name: "bio" }) ?? "").length;

  function startEdit() {
    if (!artist) return;
    reset({
      firstName:  artist.firstName,
      lastName:   artist.lastName,
      email:      artist.email,
      slug:       artist.slug ?? "",
      bio:        artist.bio ?? "",
    });
    setIsEditing(true);
  }

  async function onSave(values: EditFormValues) {
    if (!id) return;
    const result = await updateArtist({
      id,
      body: {
        firstName:       values.firstName,
        lastName:        values.lastName,
        email:           values.email,
        slug:            values.slug?.trim() || undefined,
        bio:             values.bio,
      },
    });
    if ("data" in result) {
      toast.success("Profile updated.");
      setIsEditing(false);
    } else {
      toast.error("Failed to update the profile.");
    }
  }


  if (isLoading) {
    return (
      <main className="max-w-lg mx-auto px-4 py-8 space-y-4">
        <Skeleton className="h-14 w-14 rounded-full" />
        <Skeleton className="h-6 w-48" />
        <Skeleton className="h-24 w-full" />
      </main>
    );
  }

  if (isError || !artist) {
    return (
      <main className="flex flex-col items-center justify-center gap-4 px-4 py-16">
        <p className="text-sm text-destructive-text">Creator not found.</p>
        <Button variant="ghost" size="sm" onClick={() => navigate("/discover")}>
          <ArrowLeft className="h-4 w-4 mr-1" />
          Back to Discover
        </Button>
      </main>
    );
  }

  return (
    <>
      <main className="max-w-2xl mx-auto px-4 py-8 space-y-6">
        <div className="flex items-center justify-between gap-4">
          <div className="flex items-center gap-4 min-w-0">
            <Avatar className="h-14 w-14 text-base shrink-0">
              {artist.profileImageUrl && <AvatarImage src={artist.profileImageUrl} alt="" className="object-cover" />}
              <AvatarFallback className="bg-primary text-primary-foreground font-semibold">
                {getInitials(artist.firstName, artist.lastName)}
              </AvatarFallback>
            </Avatar>
            <div className="min-w-0">
              <h1 className="font-display text-lg leading-tight truncate font-bold tracking-tight">
                {artist.firstName} {artist.lastName}
              </h1>
              <p className="text-sm text-muted-foreground">Creator</p>
            </div>
          </div>

          {isEditing ? (
            <Button
              variant="ghost"
              size="sm"
              onClick={() => setIsEditing(false)}
              disabled={isSaving}
            >
              Cancel
            </Button>
          ) : (isAdmin || isOwnProfile) && (
            <div className="flex items-center gap-2 shrink-0">
              <SubscriptionGatedButton variant="outline" size="sm" onClick={startEdit} className="gap-1.5" {...suspendedButtonProps(suspended)}>
                <Pencil className="h-3.5 w-3.5" />
                Edit
              </SubscriptionGatedButton>
            </div>
          )}
        </div>

        {suspended && <SuspendedCreatorBanner />}

        {isEditing ? (
          <form onSubmit={handleSubmit(onSave)} className="space-y-5">
            <h2 className="text-base font-semibold">Edit profile</h2>

            <div className="grid grid-cols-2 gap-4">
              <div className="space-y-1.5">
                <Label htmlFor="firstName">First name</Label>
                <Input
                  id="firstName"
                  {...register("firstName")}
                  aria-invalid={Boolean(errors.firstName)}
                />
                {errors.firstName && (
                  <p className="text-xs text-destructive-text">{errors.firstName.message}</p>
                )}
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="lastName">Last name</Label>
                <Input
                  id="lastName"
                  {...register("lastName")}
                  aria-invalid={Boolean(errors.lastName)}
                />
                {errors.lastName && (
                  <p className="text-xs text-destructive-text">{errors.lastName.message}</p>
                )}
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="email">Email</Label>
              <Input
                id="email"
                type="email"
                {...register("email")}
                aria-invalid={Boolean(errors.email)}
              />
              {errors.email && (
                <p className="text-xs text-destructive-text">{errors.email.message}</p>
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="slug">Public profile slug (optional)</Label>
              <Input
                id="slug"
                placeholder="e.g. elena-martins"
                {...register("slug")}
                aria-invalid={Boolean(errors.slug)}
              />
              <p className="text-xs text-muted-foreground">
                Used in the public portfolio URL: /artist/your-slug
              </p>
              {errors.slug && (
                <p className="text-xs text-destructive-text">{errors.slug.message}</p>
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="bio">Bio</Label>
              <Textarea
                id="bio"
                rows={6}
                aria-describedby="bio-counter"
                aria-invalid={errors.bio ? true : undefined}
                {...register("bio")}
              />
              <p
                id="bio-counter"
                className={cn("text-xs text-right", bioLength > BIO_MAX_LENGTH ? "text-destructive-text" : "text-muted-foreground")}
              >
                {bioLength} / {BIO_MAX_LENGTH}
              </p>
              {errors.bio && (
                <p className="text-xs text-destructive-text">{errors.bio.message}</p>
              )}
            </div>

            <SubscriptionGatedButton type="submit" className="w-full" disabled={isSaving}>
              {isSaving ? (
                <>
                  <Loader2 className="h-4 w-4 animate-spin" />
                  Saving…
                </>
              ) : (
                "Save Changes"
              )}
            </SubscriptionGatedButton>
          </form>
        ) : (
          <Tabs value={activeTab} onValueChange={handleTabChange}>
            <TabsList
              ref={tabListRef}
              className="h-auto w-full justify-start sm:justify-center overflow-x-auto sm:overflow-x-visible flex sm:grid sm:grid-cols-2 gap-1 sm:gap-0 scroll-smooth"
            >
              <TabsTrigger value="profile"   className="flex-none sm:flex-1 whitespace-nowrap min-h-10">Profile</TabsTrigger>
              <TabsTrigger value="social"    className="flex-none sm:flex-1 whitespace-nowrap min-h-10">Social</TabsTrigger>
            </TabsList>

            {/* Profile tab */}
            <TabsContent value="profile" className="mt-4 space-y-4">
              {(isAdmin || isOwnProfile) && (
                <Card>
                  <CardContent className="p-4 space-y-6">
                    <ProfileImageEditor artistId={artist.id} kind="photo" imageUrl={artist.profileImageUrl} suspended={suspended} />
                    <ProfileImageEditor artistId={artist.id} kind="header" imageUrl={artist.headerImageUrl} suspended={suspended} />
                  </CardContent>
                </Card>
              )}

              <Card>
                <CardContent className="p-4 space-y-3">
                  {artist.bio ? (
                    <p className="text-sm whitespace-pre-line">{artist.bio}</p>
                  ) : (isAdmin || isOwnProfile) && (
                    <p className="text-sm text-muted-foreground">No bio yet. Click Edit to write one.</p>
                  )}

                  <div className="flex items-center justify-between gap-2 text-sm">
                    <div className="flex items-center gap-2 min-w-0">
                      <Mail className="h-4 w-4 shrink-0 text-muted-foreground" />
                      <span className="truncate">{artist.email}</span>
                    </div>
                  </div>



                  <div className="flex items-center gap-2 text-xs text-muted-foreground pt-1 border-t">
                    <Calendar className="h-3.5 w-3.5 shrink-0" />
                    <span>Joined {formatDate(artist.createdAt)}</span>
                  </div>

                  {isOwnProfile && artist.slug && (
                    <a
                      href={`${SITE_URL}/artist/${artist.slug}`}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground"
                    >
                      View public profile
                      <ExternalLink className="h-3 w-3" />
                    </a>
                  )}
                </CardContent>
              </Card>


              {isAdmin && (
                <p className="text-xs text-muted-foreground text-center">
                  Last updated {formatDate(artist.updatedAt)}
                </p>
              )}
            </TabsContent>

            {/* Social tab */}
            <TabsContent value="social" className="mt-6">
              <ArtistSocialTab
                artistId={artist.id}
                firstName={artist.firstName}
                slug={artist.slug ?? null}
                canManage={isAdmin}
                isOwnProfile={isOwnProfile}
              />
            </TabsContent>
          </Tabs>
        )}
        {isAdmin && artist && (
          <p className="text-sm">
            <Link to={`/platform/creators/${artist.id}/uploads`} className="underline">Upload limits and trust tier</Link>
          </p>
        )}
      </main>

    </>
  );
}
