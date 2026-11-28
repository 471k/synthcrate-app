import { ACTION_LABELS, TARGET_LABELS, type StatementOfReasons, type TargetType } from "../moderation.types";

function formatDate(iso: string): string {
  return new Date(iso).toLocaleDateString(undefined, { day: "numeric", month: "long", year: "numeric" });
}

/** The statement of reasons as frozen at decision time (risk-areas P5.1). Placeholder wording is shown as is. */
export function StatementOfReasonsView({ statement }: { statement: StatementOfReasons }) {
  const target = TARGET_LABELS[statement.targetType as TargetType] ?? statement.targetType;
  return (
    <dl className="grid gap-2 text-sm sm:grid-cols-[10rem_1fr]">
      <dt className="text-muted-foreground">Decision</dt>
      <dd>{ACTION_LABELS[statement.action]} on {formatDate(statement.decidedAt)}</dd>
      <dt className="text-muted-foreground">{target}</dt>
      <dd>{statement.targetTitle}</dd>
      <dt className="text-muted-foreground">Ground</dt>
      <dd>{statement.groundText}</dd>
      <dt className="text-muted-foreground">Facts</dt>
      <dd className="whitespace-pre-line">{statement.factsAndCircumstances}</dd>
      <dt className="text-muted-foreground">Based on</dt>
      <dd>{statement.basedOnNotice ? "A report we received" : "Our own review"}{statement.automatedMeans ? ", with automated means" : ", reviewed by a person"}</dd>
      <dt className="text-muted-foreground">Applies</dt>
      <dd>{statement.territorialScope === "global" ? "Everywhere" : statement.territorialScope}</dd>
      <dt className="text-muted-foreground">Your options</dt>
      <dd>{statement.redressInfo}</dd>
    </dl>
  );
}
