# Parcel locker platform: overview

Sample reference notes for Kvasir. The platform described here is made up. See `README.md` in
this folder for the format.

## What it is

### OV-001 What the platform is
- Status: current
- Source: platform repository, README (2026-03-02)

The platform runs parcel lockers. A courier puts a parcel in a compartment, the recipient gets a
pickup code, and the recipient opens the compartment with that code. The platform keeps track of
every parcel from drop-off to pickup.

### OV-002 Who uses it
- Status: current
- Source: platform repository, docs/users.md (2026-03-02)

Three groups use the platform: couriers, who fill the lockers; recipients, who collect parcels;
and operations staff at the customer, who watch the lockers and help when something goes wrong.

### OV-003 Each customer has its own database
- Status: current
- Source: platform repository, docs/decisions/0004-one-database-per-customer.md

Data of one customer is never stored with data of another. A report or a feature that needs
numbers across customers has to say where those numbers are brought together.

## What it does

### OV-004 Lockers report door events
- Status: current
- Source: platform repository, locker-agent/README.md

Each locker bank sends an event when a compartment door opens or closes. Events arrive within a
few seconds when the locker is online, and are sent later when it was offline.

### OV-005 Courier app
- Status: current
- Source: platform repository, courier-app/README.md

Couriers use a phone app to scan a parcel and open a free compartment of the right size. The app
works without a network connection for one delivery round and sends its data afterwards.

### OV-006 Pickup codes
- Status: current
- Source: platform repository, docs/pickup-codes.md

A pickup code is six digits and opens one compartment once. It stops working when the parcel is
collected or when the dwell time runs out.

### OV-007 Messages to recipients
- Status: current
- Source: platform repository, notifications/README.md

The platform sends the recipient a text message or an email when a parcel is ready, and one
reminder a day before the dwell time runs out. The wording is set per customer.

### OV-008 Returns through a locker
- Status: planned
- Source: roadmap page "Returns" (2026-02-10)

Recipients will be able to hand in a return at a locker. Nothing of this is built yet.

### OV-009 Cooled compartments
- Status: draft
- Source: design page "Cooled compartments" (2026-01-15)

A design for compartments that keep food cold. It is a proposal; no decision has been made.

### OV-010 Operations dashboard
- Status: current
- Source: platform repository, dashboard/README.md

Operations staff see every locker bank of their sites: how full it is, which doors are open and
which parcels are past their dwell time. The dashboard shows one customer's sites only.

### OV-011 Nightly report by email
- Status: historical
- Source: platform repository, docs/changes.md (removed in 2025)

The platform used to send a nightly report by email. It was removed when the operations
dashboard came. Nothing sends this report today.

### OV-012 The label service stores the parcel weight
- Status: current
- Source: platform repository, label-service/README.md

When a carrier sends a parcel's label data, the label service stores the weight the carrier
stated. The platform does not weigh parcels itself.
