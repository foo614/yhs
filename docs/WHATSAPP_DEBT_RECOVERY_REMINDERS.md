# Staff WhatsApp debt recovery reminders

From 09:00 Malaysia time on the 25th, the WhatsApp worker queues one reminder per outstanding debt recovery case for the configured staff group. It reads the same case balances as the Dashboard calendar and refreshes the figures before submitting each message. An untracked or unverified repayment amount displays as **Unavailable**. A case cleared before submission is suppressed. The reminder contains the vehicle plate and amounts. Customer names, phone numbers, finance identifiers and notes stay in the portal.

Each case gets one queue entry per month. The worker shares the WhatsApp daily attempt limit. Explicit provider rate rejections may be retried on the 25th. An ambiguous provider result is held for reconciliation. A missed or expired run is not sent on a different day. Replacing the destination does not retarget already queued messages.

## Provider requirements

The feature is off by default. Before activation, verify the business has Meta Groups API eligibility and the Cloud API sender owns the intended invite-only, API-created group. Meta limits groups to eight participants. Limit membership to authorized finance staff and review it when access changes. An existing group created in the WhatsApp app cannot be used as the destination. [Meta Groups API](https://developers.facebook.com/documentation/business-messaging/whatsapp/groups)

Meta requires an approved template for business-initiated messages. Its policy restricts debt collection and does not identify a staff-only exception. Confirm with Meta that the exact internal bookkeeping use and message are permitted before enabling delivery. [WhatsApp Business Messaging Policy](https://business.whatsapp.com/policy)

Use the existing approved WhatsApp sender, signed webhook and a positive daily attempt limit. The application settings for this group are:

| Setting | Value |
| --- | --- |
| `WhatsApp:DebtRecoveryGroup:Enabled` | `true` only after verifying eligibility, group membership and template approval |
| `WhatsApp:DebtRecoveryGroup:Id` | The target ID returned by the Meta Groups API |
| `WhatsApp:DebtRecoveryGroup:Template:Key` | `staff_debt_recovery_monthly_v1` |
| `WhatsApp:DebtRecoveryGroup:Template:Name` | `staff_debt_recovery_monthly_v1` |
| `WhatsApp:DebtRecoveryGroup:Template:Language` | `en_US` |
| `WhatsApp:DebtRecoveryGroup:Template:Approved` | `true` after Meta approval |
| `WhatsApp:DebtRecoveryGroup:Template:ApprovalEvidence` | Reference for the approved template |
| `WhatsApp:DebtRecoveryGroup:Template:BodyText` | The exact approved body below |

Use a text body only, with positional parameters and no header or buttons:

```text
Internal repayment follow-up for vehicle {{1}} ({{2}}). Paid this month: {{3}}. Remaining balance: {{4}}. Review the case in YS Heng Hub.
```

The template parameters represent the vehicle plate, month, amount paid and remaining balance. For example, a RM1,000 balance with RM100 repaid this month displays **RM100.00** paid and **RM900.00** remaining. [Meta group messaging documentation](https://developers.facebook.com/documentation/business-messaging/whatsapp/groups/groups-messaging)

For production Compose, use `WHATSAPP_DEBT_RECOVERY_GROUP_ID` for the verified staff group and `WHATSAPP_DEBT_RECOVERY_GROUP_TEMPLATE_APPROVAL_EVIDENCE` for the approval reference. Set `WHATSAPP_DEBT_RECOVERY_GROUP_TEMPLATE_APPROVED=true` when the template above is approved. Switch on dispatch with `WHATSAPP_DEBT_RECOVERY_GROUP_ENABLED=true`. Both flags default to false. The production overlay passes these settings to the API. The Dashboard calendar works independently.
