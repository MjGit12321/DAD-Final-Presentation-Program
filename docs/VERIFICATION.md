# ITSD81 verification record

Verified on Windows x64 on 3 December 2026. The test catalog and customer/project data were synthetic. The xUnit tests use disposable on-disk SQLite databases initialized through the app migration.

## Acceptance scenarios

| ID | Setup and action | Expected outcome | Observed outcome |
| --- | --- | --- | --- |
| 1 | With a priced demo catalog, prepare a 2 × 3 m estimate with two extra locks, ₱300 labor, ₱10 expenses, and 10% markup. Save it and change the curtain's catalog price. | Five lines match the independently calculated quantities and totals. The estimate totals ₱1,870.00 and retains its original prices. | Passed in xUnit. Company-reference computation accuracy is pending an authorized company fixture. |
| 2 | Enter zero height and attempt to calculate or save against a priced catalog. | Clear dimension rejection with no estimate or lines written. | Passed in xUnit with a fresh database read. The published UI displayed the dimension validation message. |
| 3 | Save estimates for two projects and create a quote using the selected project's estimate. | The quote inherits that estimate's total and source link. The other project has no new quote. | Passed in xUnit. The published UI also created a ₱1,240.00 quotation from its displayed ₱1,240.00 estimate. |
| 4 | Preview and apply a valid ₱100.00 discount with a reason. | The current total and revision history agree and the original amount remains. | Passed in xUnit. The published UI showed a committed ₱1,140.00 total and an explicit ₱1,240.00 → ₱1,140.00 history entry. |
| 5 | Begin a valid second discount and use a SQLite trigger to fail the history insert. | The prior amount and history survive. No new revision is persisted. | Passed in xUnit. The second write raised the injected error. A fresh read found the preceding ₱1,770.00 total and one revision. |
| 6 | Attempt to quote a nonexistent estimate or an estimate for another project. | Reject the request and create no quotation. | Passed in xUnit with a fresh database read. |
| 7 | Save a project estimate, quotation, and revision, then close and reopen the app. | The estimate link, revised amount, and history survive. | Passed in the published Windows UI with the same database file. Also passed with a recreated service and rerun migrations in xUnit. |

The automated suite also covers changed catalog prices between preview and save, excess discounts, and stale quotation previews.

## Separate Windows release check

- Published the self-contained `win-x64` application and launched `JossSteel.exe` directly outside Visual Studio with an explicit `JOSSSTEEL_DB_PATH` in the workspace.
- The main window rendered its theme and controls, opened the disposable SQLite file, applied migrations, and displayed database readiness. The test setup preloaded synthetic reference prices. Customer, project, estimate, quotation, and revision records were created through the UI.
- Checked the invalid-height feedback, itemized estimation workflow, quote source link, discount preview, and committed history. Closed the process, relaunched it, reopened the project, and confirmed the same saved estimate, quote amount, and revision.
- Launched separately with the database path pointed at a directory. The window stayed open, disabled the workflows, displayed a path/permissions error, and left **Reload database** available.
- The check used the development workstation. Installation or launch on a separate clean Windows computer has not been verified.

## Sample workspace and UI refresh

- The updated Windows release opened the sample workspace from the header and listed all three fictional projects. The original workshop window remained open and showed no estimates or quotations in its disposable database.
- The estimate view displayed quantities, unit prices, and line totals in columns, including the extra lock. The quotation view showed the ₱21,316.40 original and ₱20,566.40 revised amounts and both dated revision entries.
- The sample integration test verified database separation, linked sample records, and that reloading the sample leaves edited prices and saved estimates intact. The updated xUnit suite passed all 10 tests.

## 7 December 2026 feedback verification

- Baseline: 10 xUnit tests passed. After separating Domain, Application, Infrastructure, and the four desktop Views/ViewModels, all 13 tests passed. This reran all seven acceptance scenarios above, including the injected second-write failure, and added checks for estimate draft isolation, discount draft isolation, and database-level foreign keys.
- Draft tests simulated the UI temporarily deselecting a record during a list refresh. Estimate and discount inputs survived reloading the same record. Switching projects or quotations cleared the corresponding draft. An externally committed revision invalidated its stale discount preview while preserving the inputs for review.
- EF Core reported no changes since the last migration. The published release initialized a fresh empty workshop database and opened a disposable copy from the previous release. SQLite reported `integrity_check = ok`, no foreign key violations, and the original migration ID. The pre-existing estimate, quotation, and revision remained linked.
- On the Windows workstation, the self-contained release launched outside Visual Studio. A newly entered customer and project accepted a saved 2 × 3 m estimate after rejecting zero height. The linked quotation inherited ₱1,240.00. A ₱100.00 discount yielded ₱1,140.00 with a history entry. Closing and reopening the app retrieved the same estimate, quotation, and revision.
- The published release opened the separate sample workspace. With the workshop database path pointed at a directory, it displayed a database error, disabled workflow controls, and kept the reload control available.
- Company-verified formulas or explicit approval of provisional rules, documented instructor scope approval and verified member IDs remain pending. The smoke test used this workstation. Repeat it on the presentation computer if it is a different machine.

## Live demonstration plan

| Time | Demonstration |
| --- | --- |
| 0:00–1:00 | Launch the published executable, explain the manual roll-up door scope, and identify the prepared demo catalog and provisional rules. |
| 1:00–3:30 | Create a customer and project, show a zero-height rejection, then correct the dimensions and save a reviewed itemized estimate with an extra. |
| 3:30–5:30 | Select the saved estimate as the quotation source, save the initial quotation, and apply a discount with a reason. Show both totals and the revision row. |
| 5:30–6:45 | Close and reopen the app, then retrieve the same project, estimate, and quotation history. |
| 6:45–9:00 | Show the failed second-write test and its unchanged saved state. Explain the database relationships, the four projects in the solution, and the responsibilities of the two workflows. |

Prepare the source solution, the instructor-approved A–J scope sheet, the ERD, the test project and this record, the full published application folder, and the README for submission. Use the actual Midterm submission and instructor approval record to finalize the scope.
