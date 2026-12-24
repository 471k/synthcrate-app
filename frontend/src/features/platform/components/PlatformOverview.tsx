import { Link } from "react-router-dom";
import { Activity, CreditCard, HelpCircle, MessageSquare, ScrollText, ShieldAlert } from "lucide-react";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";

// The admin's landing page while the Billing module is off (P4). The template's dashboard is built from
// subscription and MRR data whose endpoints are not mapped then, so instead of a page of failed requests it
// shows the admin tools that are always on.
const TOOLS = [
  { label: "Live Traffic",    href: "/platform/traffic",         icon: Activity,      text: "Who is on the site right now, and where." },
  { label: "Audit Log",       href: "/platform/audit-log",       icon: ScrollText,    text: "Every recorded admin and account action." },
  { label: "Feedback",        href: "/platform/feedback",        icon: MessageSquare, text: "Bug reports and suggestions from users." },
  { label: "Moderation",      href: "/platform/moderation",      icon: ShieldAlert,   text: "Reports, decisions, appeals and flags." },
  { label: "Help Insights",   href: "/platform/help-insights",   icon: HelpCircle,    text: "What people search for in Help." },
  { label: "Plans",           href: "/platform/plans",           icon: CreditCard,    text: "The plans on offer and their limits." },
] as const;

export function PlatformOverview() {
  useDocumentMeta({ title: "Platform Overview — Platform Admin", canonical: "/platform" });

  return (
    <div className="min-h-screen bg-background">
      <main className="max-w-3xl mx-auto px-4 py-8 space-y-6">
        <h1 className="font-display text-xl font-bold tracking-tight">Platform Overview</h1>
        <ul className="grid grid-cols-1 page-md:grid-cols-2 gap-3" aria-label="Admin tools">
          {TOOLS.map(({ label, href, icon: Icon, text }) => (
            <li key={href}>
              <Link
                to={href}
                className="flex items-start gap-3 rounded-md border p-4 hover:bg-muted/40 transition-colors"
              >
                <Icon className="h-5 w-5 shrink-0 mt-0.5" aria-hidden="true" />
                <span className="min-w-0 break-words">
                  <span className="block font-medium">{label}</span>
                  <span className="block text-sm text-muted-foreground">{text}</span>
                </span>
              </Link>
            </li>
          ))}
        </ul>
      </main>
    </div>
  );
}
