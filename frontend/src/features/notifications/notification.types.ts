export interface NotificationLogResponse {
  id:            string;
  recipientId:   string | null;
  recipientName: string | null;
  channel:       "Email" | "Sms" | "InApp";
  subject:     string | null;
  body:        string;
  sentAt:      string | null;
  isSuccess:   boolean;
  createdAt:   string;
}

/** D32 (PD49): a single-use, 60-second link to one email's preview, for the preview frame. */
export interface NotificationPreviewLink {
  url:       string;
  expiresAt: string;
}

export interface NotificationsFilter {
  recipientId?: string;
  channel?:     "Email" | "Sms" | "InApp";
  from?:        string;
  to?:          string;
}

export type NotificationType =
  | "AppointmentCreated"
  | "AppointmentConfirmed"
  | "AppointmentCancelled"
  | "DepositCaptured"
  | "PaymentRefunded"
  | "IntakeFormSubmitted"
  | "ConsentFormSigned"
  | "DesignReviewed"
  | "MessageReceived"
  | "DepositHoldLost";

export type NotificationChannel = "Email" | "Sms";

export interface NotificationPreferenceItem {
  type:      NotificationType;
  channel:   NotificationChannel;
  isEnabled: boolean;
}

export interface NotificationPreferencesResponse {
  preferences: NotificationPreferenceItem[];
}
