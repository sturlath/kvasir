# Parcel locker platform: integrations

Sample reference notes for Kvasir. The platform described here is made up.

### IN-001 Carrier systems are read only
- Status: current
- Source: platform repository, docs/decisions/0007-read-only-carrier-access.md

The platform reads parcel and label data from carrier systems. It never writes to them. A feature
that needs to change something at a carrier has to go through that carrier's own process.

### IN-002 Label printing at the locker
- Status: current
- Source: platform repository, label-service/README.md

A locker bank with a printer can print a label for a parcel that is handed in there. Not every
locker bank has a printer.

### IN-003 Text message and email provider
- Status: current
- Source: platform repository, notifications/README.md

Messages to recipients go out through one outside provider. The platform records whether a
message was handed over, not whether it was read.

### IN-004 Payment on pickup
- Status: planned
- Source: roadmap page "Payment on pickup" (2026-02-10)

Recipients will be able to pay for a parcel at the locker before the door opens. Not built yet.

### IN-005 Data export for customers
- Status: current
- Source: platform repository, export/README.md

A customer can download its own parcel history as a file, one row per parcel, for the last
thirteen months.

### IN-006 Single sign-on for operations staff
- Status: draft
- Source: design page "Sign-in" (2026-01-20)

A proposal to let operations staff sign in with their company account. It is not decided.
