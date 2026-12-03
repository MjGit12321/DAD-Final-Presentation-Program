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
