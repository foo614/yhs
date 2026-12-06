# Monthly staff WhatsApp repayment reminders

Boss Admin sets the day of the month and time under Settings → Staff WhatsApp → Reminder settings. The default is the 25th at 09:00 Malaysia time. In shorter months, the last calendar day is used. After a monthly run is queued, schedule edits apply from the next month. Choosing a time that has already passed this month also applies the change from next month. The settings response reports the effective month.

Dashboard Calendar shows the cases on the effective reminder date. From the configured time that day, the background worker sends an individual staff notification for each open case with an outstanding balance to verified Loan and Boss Admin users. A staff member with both roles receives a single notification per case and month.

For example, when RM100 has been repaid this month against a RM1,000 balance, both channels show RM100.00 paid and RM900.00 remaining. When a case has no verified repayment history, the monthly figure displays as unavailable. Before submission the sender checks the recipient's current access and recalculates the amounts. Clearing the case suppresses a pending message.

## Delivery

The worker reuses the existing staff WhatsApp sender, the approved English staff notice template (`staff_notice_v1` in the Portal configuration), staff phone bindings, dispatch history and daily attempt limit. Messages go directly to each eligible staff member's linked WhatsApp number. The monthly scheduler does not require a Meta group ID. Customer names, contact details, invoice numbers and notes stay in the Portal.

The worker may retry an explicit rate rejection until midnight on the scheduled day. It holds ambiguous provider results for reconciliation. Dashboard Calendar works independently of WhatsApp delivery.
