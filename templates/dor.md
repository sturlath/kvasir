# Readiness: the DOR ladder

DOR stands for Definition of Ready: how much of a feature is written down before a team plans it.

| DOR | Has | To move up |
|---|---|---|
| 0 (default) | Title only | The Product Manager writes a hypothesis (if needed) and a description, and assigns the feature to a Product Owner. |
| 1 | Title, hypothesis, owner ("Assigned to"), description | The Software Product Manager works with the Product Owner and Tech Lead on solution direction, high-level estimates and acceptance criteria. |
| 2 | Title, hypothesis, owner, description, solution direction (when necessary), acceptance criteria | The Product Owner works with the team on an initial estimate. |

Kvasir aims to bring a feature to DOR 2 from the business side. Estimates stay with the team.

## How Kvasir decides the level

Only confirmed brief content counts. Readiness never depends on the AI's opinion alone.

**DOR 1** when all of these are confirmed:

- Feature name (title)
- Hypothesis (both the belief and the signal)
- Problem & Context (the description)
- Requested by, or a Product Manager (the owner)

**DOR 2** when DOR 1 holds, and:

- at least one acceptance criterion is confirmed;
- every acceptance criterion has been reviewed by the Tester lens and either passed, or was
  flagged and the requester chose to keep it as it is (the flag is shown on the page);
  a criterion the Tester lens has not reviewed, or whose review failed to run, does not count;
- Solution Direction is confirmed, or the requester confirmed "none given".

When the requester edits a line, their own wording is confirmed, and the line needs a new
Tester review. A line Kvasir rewrites is a new suggestion until the requester accepts it.

## Planning parts (second meter)

Not part of DOR, but the team's kickoff starts faster when these are present:
Goals, Non-Goals, Risks & Unknowns, Deliverables (in Acceptance Criteria / Deliverables).
Show it as "Planning parts: n of 4", and name the ones still missing.
