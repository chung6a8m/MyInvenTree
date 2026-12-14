# Task 8 — supplemental capture and compatibility gate

Base: Task 7 merge `cfacc61c53aa99c096455793f899aa445093d10a`; upstream `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924`.

## Source audit and capture stage

Pinned [ApiEndpoints](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/lib/enums/ApiEndpoints.tsx), [Api](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/lib/functions/Api.tsx), [states](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/states.tsx), [App](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/App.tsx), and [metadata](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/metadata.py) establish the known startup GET paths and trace-end POST; metadata actions are filtered by actual method/actor/object permission. PATCH consumes PUT metadata in React; OPTIONS does not authorize a mutation.

The new isolated capture workflow observes server info, auth config, combined user-me, global/user settings, status, icons, trace end, Part detail read/HEAD/missing object and OPTIONS under anonymous/restricted/admin contexts, plus body/context/dependent negative cases. Uses a real login on the normal instance and the already audited TESTING-mode driver oracle for dependent metadata. Part snapshots must remain equal across OPTIONS; no Part write or label-print POST. No upstream changes or MFA override. It records scrubbed review candidates, not new strict fixtures. Unknown text and all setting values are withheld: source audit/review of the required public values is necessary before implementation. No raw payload logs or artifacts. Candidate names are exploratory, not acceptance denominator changes.

## Test-first and acceptance

- The existing reviewed `auth-bootstrap-01` supplies the anonymous public shape for the first HTTP contract test. CI runs the compatibility project in Debug/Release.
- Remaining supplemental candidates must be reviewed before their corresponding endpoints are implemented. Capture is not parity. No changes to the 11 P0 fixtures; no endpoint or workflow promoted to Verified.
- Actual React startup and unknown optional requests still require Task 9 browser acceptance.
