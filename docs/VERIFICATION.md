# ITSD81 final-project verification record

Updated 11 December 2026 for the current manual roll-up-door costing and quotation mini-system. This record separates executed automated checks from published-app checks and remaining manual release checks for the final submission.

## Scope and selected advanced capability

- Workflow 1: prepare/review project and panel material costing, preserve editable inputs, and persist the finalized costing snapshot.
- Workflow 2: issue a quotation from reviewed costing, retrieve records, and save material/measurement or discount revisions with history.
- Shared information: customer-linked project, costing inputs, captured estimate-line quantities/prices, and quotation-to-estimate links.
- Advanced capability: **Option A - Transactional Business Processing**, coordinating quotation amount/state with revision history, including rollback on a controlled required-write failure.

Save draft preserves unfinished inputs. Captured final line prices are persisted when reviewed costing/quotation finalization succeeds. Do not describe an unfinished draft as a frozen approved price snapshot.

The submitted reconciliation sheet originally deferred PDF export and described discount-focused revisions. PDF preview/export, multi-panel costing, and broader quotation editing were subsequently requested by the group and should be briefly explained in the final submission. The teacher's later instruction allows continued work without resubmitting the sheet or waiting for individual approval; this record does not invent an approval decision.

## Executed automated verification

| Run | Command / evidence | Actual result |
| --- | --- | --- |
| Baseline Debug, 11 Dec 2026 | dotnet test JossSteel.slnx --no-restore --verbosity minimal | 40 passed, 2 failed. Both failures were outdated expectations: 0% reset markup and blank remarks after revision. |
| Expanded Debug regression | Same command after correcting expectations and adding panel tests | 62 passed, 0 failed, 0 skipped. |
| Release regression | dotnet test JossSteel.slnx --configuration Release --no-restore --verbosity minimal | 62 passed, 0 failed, 0 skipped. Compilation/tests completed without warnings after cleanup. |
| Latest Release check after price update | Same Release command, including price migration and removed-lock-selection coverage | **63 passed, 0 failed, 0 skipped.** Runner duration: 20 seconds. No compiler/test warnings were reported. |

Tests use disposable on-disk SQLite databases, fresh initialization/migrations, and fresh reads where persisted-state claims require them. The workshop operational database was not used. PDF tests generate PDF/PNG data in memory. No latest desktop UI session, self-contained release launch, or visual PDF inspection was performed in these runs.

Evidence is reproducible from tests/JossSteel.Tests/WorkflowTests.cs and tests/JossSteel.Tests/PanelWorkflowTests.cs. The 63 cases include parameterized theory cases; they are not 63 end-to-end acceptance scenarios. Fixtures explicitly set synthetic prices, so their totals are not quotations using the latest workshop catalog.

## Eight acceptance scenarios

These scenarios cover both workflows, their relationship, rejection, persistence/integrity, Option A, and unsuccessful processing. One scenario may map to several automated assertions.

| ID / actor | Requirement and controlled setup | Action | Expected business and persisted result | Verification / actual result |
| --- | --- | --- | --- | --- |
| A1 - Estimator | W1 success. Existing customer/project and priced catalog; controlled 2 m high x 3 m wide job. | Calculate/save costing, change a catalog price, and retrieve the saved estimate. | BOM and totals match independently worked values; saved quantities/prices and total remain unchanged after the catalog edit. | EstimateMatchesIndependentlyWorkedDemoFixtureAndRetainsHistoricalPrices. Automated: passed. |
| A2 - Estimator | W1 rejection. Project and valid catalog. | Attempt zero height, invalid costs/material references, or a customer without phone. | Appropriate rejection; no invalid operational rows created. | ZeroHeightRejectsEstimateWithoutWritingRows, MissingAndOutOfRangeInputsAreRejectedBeforeWrites, MissingPhoneNumberIsRejectedWithoutCreatingACustomer. Automated: passed. Field placement/legibility remains manual. |
| A3 - Quotation preparer | W2 success and interaction. Two projects with saved estimates. | Issue a quote from the selected estimate; attempt mismatched/nonexistent sources. | Correct source and amount; other project unchanged. Invalid source creates no quotation. | QuoteInheritsSelectedEstimateAndLeavesOtherProjectUnchanged, QuotationRejectsMissingAndCrossProjectEstimates. Automated: passed. |
| A4 - Quotation preparer | Option A success. Existing quote and expected revision. | Apply valid discount/reason; separately edit/review costing and finalize a revision. | Amount, costing reference where applicable, ordered history, reason, and Revised remarks agree. Stale/excessive changes are rejected. | RevisionCommitsTheCurrentAmountAndHistoryTogether, InvalidOrStaleDiscountLeavesCommittedHistoryIntact, RevisedPriceRequiresFreshApproval, EditingApprovedQuotationRequestsFreshApprovalAndKeepsHistory. Automated: passed. |
| A5 - Quotation preparer | Option A failure. A SQLite trigger rejects the essential history insert in a disposable database. | Attempt a valid revision. | Error raised; fresh read shows prior amount/remarks/version and no partial history. Failed costing edit also leaves no new estimate. | FailedSecondWriteRollsBackTheFirstWrite, FailedQuotationEditKeepsTheApprovedQuoteAndDoesNotAddAnEstimate. Automated: passed. |
| A6 - Estimator | Multi-panel rules. 2-5 panels, each 1.5 m wide x 2 m high; catalog. Other cases use unequal widths and angle-bar cuts. | Generate/save BOMs, pool 6 m cuts, edit widths and spring choice. | Per panel: 33 curtain slats x 1.47 m and 8 covers x 1.5 m. Pipe pieces = ceiling(N/4); square bars = ceiling(N/2); center supports/footbolts = N-1. Markup excludes labor/expenses. Two widths rebalance; 3+ stay independent and mismatched sums block review. Manual springs update wheels. | MultiPanelTakeoffPoolsCutsAndKeepsMaterialOnlyMarkup, AddedAngleBarAutomaticallyPoolsSixMetreCutsAcrossPanels, TwoPanelsBalanceWidthsButThreePanelsRemainIndependent, MatrixSpringCanBeOverriddenAndWheelQuantityFollowsTheChoice, PanelRulesTests. Automated: passed. |
| A7 - Quotation preparer | PDF/history accuracy and price migration. Saved unequal 2 m/3 m panels, discount, and existing quote. | Allocate panel prices, generate PDF/PNG, change catalog rates, and apply price migration to an older database. | Panel prices follow saved costs and sum exactly to selected total. PDF/preview generation succeeds. Supplied prices install and Additional lock disappears from new selection; saved totals remain. | PanelPriceAllocationUsesSavedCostsAndPreservesDiscountedTotal, QuotationProducesPdfAndPngPreviewWithLongFields, ConfirmedWorkshopPriceUpgradePreservesSavedQuotationAmounts. Automated: passed. Visual layout and save-dialog/file-writing behavior remain manual. PDF supports the workflow; Option A remains selected. |
| A8 - Office staff | Persistence, unavailable dependency, final release. Windows x64 published folder and isolated demo database. | Complete workflows, close/reopen EXE, retrieve record, and try unavailable database path. | Costing/quotation/history survive restart; assets/configuration work outside Visual Studio. Unavailable database neither erases data nor falsely reports success; recovery is possible. | ReinitializationRetainsEstimatesQuotationsAndRevisionHistory, ExistingDatabaseUpgradePreservesRecordsAndCustomMaterialIds, UnavailableDatabaseCanBeRetriedAfterThePathIsRepaired, FK/stale-operation tests: automated passed. Published UI costing/quotation and executable restart checks passed on 11 Dec 2026; unavailable-path UI recovery remains pending. |

### Controlled calculation reference

A1 overrides catalog prices and includes a legacy extra-lock reference to verify historical compatibility. This does not make Additional lock available in current UI selection.

- Opening: 2 m high x 3 m wide, 0.4 mm Silver, 13-inch plates.
- Curtain: 33 x 2.97 m = 98.01 m at PHP 32/m = PHP 3,136.32.
- Covers: 8 x 3 m = 24 m at PHP 32/m = PHP 768.00.
- Remaining synthetic amounts: guides 500.00, bottom bar 784.00, plates 500.00, pipe 650.00, square bar 450.00, wheels 600.00, springs 900.00, legacy extra 150.00.
- Materials: PHP 8,438.32. Material-only markup at 10%: PHP 843.83.
- Labor 300.00 plus expenses 10.00 gives **PHP 9,592.15**.
- These expectations belong to the controlled fixture, not the current workshop selling price or a company-certified reference job.

## Rule and reference-data evidence

The group supplied the 62 mm effective slat width, 30 mm curtain clearance, cover counts, spring matrix, panel supports, six-metre cutting basis, and partial rates through workshop discussions. The latest migration test checks footbolt 45; 8 ft side/center guides 244/488; 16 ft springs 408; square bar 140; pipe 660; wheel 42; and 13/14-inch side/center plates 284, in PHP.

Other rates may remain examples. Passing tests verify controlled inputs and supplied rules; they do not independently certify every fabrication decision, measurement, or supplier price.

## Separate published-release check - 11 December 2026

Earlier notes recorded successful published-app checks on 3 and 7 December 2026. Those checks predate the current panel, spring, price, and PDF changes. Old amounts/UI behavior must not be represented as verification of the latest release.

Use the submitted release on the recording/presentation computer. Record actual date, build/commit or package identifier, environment, database path, result, and limitations.

| Check | Expected outcome | Current evidence |
| --- | --- | --- |
| Publish self-contained Windows x64; run JossSteel.exe outside Visual Studio | Complete folder includes runtime, native dependencies, logo, and XAML resources. | Passed: self-contained release/win-x64/JossSteel.exe launched outside Visual Studio with an isolated QA database. |
| Customer/project through costing and quotation issuance | Correct selected records, BOM, totals, saved quotation, and source link. | Passed in published UI: customer/project, unequal two-panel costing, save/reopen draft, review and quotation issuance. |
| Inline rejection and correction | Missing phone or invalid dimension blocks save with understandable feedback. | Missing phone blocked customer save with an inline required message; corrected input saved successfully. Other invalid-field visuals were not exhaustively tested. |
| Save discount/edit revision | Correct total/history and Revised remarks; prior versions retrievable. | Published UI discount revision passed; R1 total/reason and Revised remarks displayed. Original version retrieved after restart. Post-save validation display issue noted below; material-edit revision UI was not repeated in this run. |
| Close/reopen EXE against the same database | Saved costing, quotation, and history retrieved unchanged. | Passed: QA EXE closed normally and reopened against the same database. Current/original quotation and previous draft remained visible; all six operational-table snapshots matched exactly. |
| Unavailable database path and recovery | No fabricated success/destructive reset; Settings feedback and Reload recover after correction. | Automated recovery passed; published UI check pending. |
| Preview/save one- and five-panel PDF | One readable page, correct table/prices/total/contact/validity, hidden markup; cancellation/unwritable destination handled honestly. | Two-panel preview and actual PDF export passed: one readable page, correct unequal prices/total/contact/validity, hidden markup. One/five-panel visual cases and cancel/unwritable-destination checks remain pending. |
| Dropdowns, scrolling, confirmations, light/dark mode | Text/controls usable at target display size. | User feedback drove changes; no formal latest visual pass claimed. |

### Published QA evidence and observed issue

- Environment: Windows x64; self-contained published folder `release/win-x64`, launched outside Visual Studio. Published `JossSteel.dll` SHA-256: `C4CC97A0E8A259A210CC8FF2C5281BC63AAF9E46265837D97CD18C25E31936C6`. This package includes uncommitted workspace changes; a commit alone does not identify it.
- Isolated database: `.tmp/published-qa-20261211/published-qa.sqlite`; workshop operational data was not used. Fictional customer QA Release Customer, project QA Two Panel Door, opening 5 m x 2 m, panel widths 2/3 m, heights 2 m, 13-inch plates, 0.4 mm Silver.
- Materials PHP 11,893.64; material-only 10% markup PHP 1,189.36; labor PHP 300 and expenses PHP 100; initial quotation PHP 13,483.00. A PHP 100 discount produced R1 PHP 13,383.00 with reason and Revised remarks.
- Draft reopened with measurements and costs intact before finalization. After closing/reopening the EXE, records list retained R1, Original and Previous draft; original and R1 details were retrieved. Exact before/after comparison passed for Customers (1), Projects (1), Estimates (2), EstimateLines (19), Quotations (1), QuotationRevisions (1). Snapshot evidence: `.tmp/published-qa-20261211/before-restart.json`.
- Exported PDF: `QA Two Panel Door - Quotation 1 - Q-2026-001 - R1.pdf` in Downloads; analysis copy `.tmp/published-qa-20261211/QA-Two-Panel-Quotation-R1.pdf`. Text extraction and rendered-page inspection passed. Panel amounts PHP 5,388.05 / PHP 7,994.95 sum to PHP 13,383.00. Contact shows phone / email; validity is one week; markup is hidden.
- **Observed UI issue:** after successful discount revision, cleared Discount and Reason fields immediately display required-field messages. The revision saves correctly; stale validation feedback is misleading. The subsequent source fix resets touched validation state after the cleared text bindings finish. Release build and all 63 tests passed after the fix; the corrected published UI has not yet been retested.

## Recorded demonstration plan

Use the teacher's video format. No new slides, mockups, separate demonstration report, or elaborate editing are required. Both members should contribute verbally; use fictional customer data.

1. **Introduction/scope:** estimator and quotation-preparer roles, manual roll-up-door boundary, two workflows, Option A, and brief changes from the submitted sheet.
2. **Workflow 1:** add/select customer/project, enter measurements, show material quantities/costs, save/reopen a draft, and explain when final prices become captured snapshots.
3. **Workflow 2:** review/finalize the quote, retrieve it, revise an amount or measurement with reason, and show prior/current versions and Revised remarks.
4. **Advanced capability:** successful revision plus xUnit required-write-failure evidence proving rollback. Do not damage the demonstration database to manufacture failure.
5. **Validation/persistence:** reject missing phone or invalid height, correct it, then close/reopen and retrieve saved costing, quotation, and history.
6. **Published app/conclusion:** establish use of the submitted self-contained Windows x64 EXE; state important limitations or incomplete items.

Suggested data: fictional customer with phone/email and project address; 5 m wide x 2 m high opening; panels 2 m and 3 m wide; 13-inch plates, 0.4 mm Silver. Curtain cut lengths: 1.97/2.97 m; covers: 2/3 m; pooled purchases: one 6 m pipe and two 6 m square bars. Use displayed catalog prices, not A1's synthetic total.

The handout's original 8-10 minute live-demo baseline is only a planning reference. The pasted later video notice omits a numerical recommended duration; no replacement limit is asserted here.

## Limitations and submission checks

- Panels over 6 m currently assume barrel lengths can be combined; installer approval of joining is unresolved.
- Heights over 14 ft need an installer-confirmed guide arrangement.
- Over 16 short cuts per material use best-fit packing, not guaranteed globally minimum waste.
- Labor/expenses and common costs are allocated; they are not separate recorded labor charges per panel.
- Published two-panel workflow, PDF and restart checks passed as recorded above. Unavailable-path UI recovery, unusually long PDF fields, five-panel readability and broader visual checks remain pending.
- Include source, submitted reconciliation sheet/change explanation, current ERD, xUnit project and this record, full published release, README, and video/access link.
- Verify member names/student IDs against the actual sheet/roster. Do not invent approval, membership, release, or manual-test outcomes.
- New tests, warning cleanup, and prices may be uncommitted; check Git state when packaging the submission.

This record includes the executed automated checks and the separate published desktop QA session above. No application source code was changed during the published-app QA session.
