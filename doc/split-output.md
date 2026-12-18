# Cut marks and multiple-PDF export

The rules below extend the output strip in [ui-design.md](ui-design.md) and its [architecture](architecture.md).

## Overview

Keep one output strip. A **cut** between two pages ends one PDF and starts the next. The user can add a cut to any gap, add cuts to every gap in one click, and remove any unwanted cut. Nothing is exported until **Save**.

![Proposed output strip with cuts](media/split-output-dark.svg)

*Dark-theme mockup: five pages, with cuts after pages 1, 2 and 4, produce four PDFs. The uncut gap after page 3 has a dimmed scissors button; the other gaps contain removable cuts. The source area is abbreviated.*

## Interaction

- Add **Cut all** with a scissors icon to the main toolbar, alongside the output-editing actions. It is always present (disabled for fewer than two pages). When not all gaps are cut, it adds a cut to every gap between output pages, including off-screen pages, leaving existing cuts alone. When all possible cut positions are selected, the button turns into **Uncut all** and removes all cuts.
- Each gap between two output pages is an individual toggle. An uncut gap always shows a dimmed scissors button, with tooltip **Add cut after page N**. A cut gap shows a brighter scissors button and a thin dashed line; its tooltip is **Remove cut after page N**. Clicking toggles that gap only. There are no cuts before the first page or after the last.
- A cut means a file boundary, not a page or a selection. The scissors control is keyboard-focusable, has a matching accessible name, responds to Enter/Space and does not change page selection. The output gap is 28 px wide; give the control the whole gap as a hit target. Its appearance must remain usable at every zoom level and on touch without requiring hover.
- The scissors have a slim, narrow silhouette and point **up**, with handles below the blades, in the gaps and on **Cut all**. Gap scissors sit at the bottom of the thumbnail. Cuts use `Icon` in both themes with a transparent background at rest, when active, and on hover so the selection outline around an adjacent page is never covered. Uncut scissors use 65 % opacity so they stay subdued, while remaining enabled and visible. Hover/focus brightens either state and uses a visible focus outline. Active cuts render the scissors with a thicker stroke (`1.8 px`) and show a `1.5 px` dashed line starting just above the scissors, so the two states are clearly distinct and neither resembles the solid violet drag insertion marker. Page thumbnails remain the focus.
- The output summary shows the page count and, only when cuts exist, the resulting file count: **5 pages · 4 PDFs**. The save button reads **Save 4 PDFs…** when split, otherwise retains **Save PDF…**. The scissors button stays available as an icon with tooltip when the toolbar collapses; check that the longer save label fits at the minimum window width.
- Adding/removing one cut, **Cut all**, and **Uncut all** are each one undoable action. No-op actions do not add history. Rotation and markup do not affect cuts. Cuts are output-session state, not embedded in source PDFs or saved as PDF annotations.
- Cuts remain visible while editing and after a successful or failed save, so saving again preserves the same split. Closing the app discards them with the rest of the session.

### Editing pages around cuts

Cuts belong to positions in the strip, not to source pages. Dragging or copying pages moves/copies only pages, not cuts; the stationary cuts still divide the pages around them. A drop in a cut gap can be made on either side of the cut: show the existing violet insertion bar on that side so the resulting group is unambiguous. Inserting a source page or a dropped PDF follows the same rule. A cut is not itself draggable.

To keep every output file nonempty, after any page insertion, move or deletion normalize the strip: remove cuts at either end and collapse consecutive cuts to one. For example, deleting the middle page of `A | B | C` produces `A | C`; deleting `A` from `A | B` produces `B`. Such normalization is part of the same undo step as the page edit; undo restores both pages and cuts. Deleting all pages leaves no cuts. **Merge all** replaces the entire output as it does today and therefore removes its cuts; undo restores the prior output and cuts.

## Saving

- **No cuts:** preserve today's single-file picker, filename, overwrite handling, toast and output; do not append `_1`.
- **One or more cuts:** `Ctrl+S` / Save opens a save picker titled **Choose base name for PDFs**, initially `output.pdf` in Desktop. The chosen path supplies the directory and base name; it is not itself written. Strip one final `.pdf` extension case-insensitively, then append `_<number>.pdf` in the same directory. Dots and existing numeric suffixes in the base are preserved: `report.v2.pdf` becomes `report.v2_1.pdf`, and `report_1.pdf` becomes `report_1_1.pdf`.
- Number from 1 in output order. Pad each number to the decimal digit count of the **total number of PDFs**, not the number of cuts:

  | PDFs | First and last names for base `report.pdf` |
  |------|--------------------------------------------|
  | 2 | `report_1.pdf` … `report_2.pdf` |
  | 9 | `report_1.pdf` … `report_9.pdf` |
  | 10 | `report_01.pdf` … `report_10.pdf` |
  | 99 | `report_01.pdf` … `report_99.pdf` |
  | 100 | `report_001.pdf` … `report_100.pdf` |

  Generalize to larger counts; use invariant ASCII digits. Each nonempty segment retains its page order, rotations, duplicates and markups.
- The picker must not ask to overwrite the *base* path in split mode, because that path is not a target. Before writing, derive the complete set of actual names and check them. If any already exist, show one confirmation listing the conflicting names and ask to **Replace files** or **Cancel**; cancellation writes nothing. Existing files not in the derived set are untouched. On Windows, compare target paths case-insensitively. If a target appears or changes after the check, do not silently overwrite it: abort or ask for renewed confirmation.
- In split mode, reject a target that is the path of any real source document referenced by the snapshot, including a removed source still used by the output, and explain which target conflicts. This avoids replacing an input during a batch; it does not change existing single-file save behaviour.
- Capture one immutable output snapshot for the operation and prevent edits while the picker/confirmation/save is in progress. Show aggregate progress across all pages and files. On success, show **Saved 4 PDFs** with **Show in folder** (select the first file); do not offer an ambiguous **Open** action for the batch. The output and cuts remain available for further editing.
- Compose each segment to a unique temporary file in the chosen directory before installing any final files. If composition fails, leave existing destinations untouched and remove the temporary files. File installation across several names is not an atomic filesystem transaction: if a later replacement fails, stop, attempt to restore already replaced files from backups, and report precisely which files were installed, restored or could not be restored. Never claim the whole batch succeeded after a partial failure. Remove temporary/backup files only when safe; report any cleanup failures. Cancel or an error must not clear cuts.

## Implementation

1. **Core output state:** `SessionState` stores pages and sorted page-gap cut positions. `Session` transforms cuts as independent strip positions, normalizes them after page edits and includes them in undo snapshots.
2. **Output view and dragging:** each virtualized output page hosts the gap control after it; `DragController` maps the two sides of a cut to distinct insertion positions without changing page indices.
3. **Export:** `SplitPdfExporter` partitions a snapshot, validates and hashes destinations, and calls `IPdfComposer.ComposeAsync` for each segment. `IMainView` supplies the split picker and confirmation.
4. **Failure safety:** batch installation uses staging files and backups, checks the moved original against its confirmed hash, and attempts rollback on failure. Cleanup and rollback failures include recovery paths.

## Verification

- Unit tests for individual toggles, cut-all/clear-all, no-ops, undo/redo, and page insert/move/copy/delete on both sides of cuts, including normalization and Merge all.
- Partition and naming tests for 0 cuts, 1 cut, all gaps, dotted/numbered bases and 9/10 and 99/100 outputs; assert exact paths and page sequences.
- PDF round-trips for mixed-source pages, rotation, duplication and annotations in different segments; verify no empty PDF and that the source files remain intact.
- Save orchestration tests for picker cancellation, conflicts and declined replacement, destination changes after checking, composition failures, installation/rollback failures, cleanup reporting and aggregate progress. Confirm failed saves retain cuts and never report full success.
- UI checks in both themes and at minimum width/zoom extremes: single and all cuts, remove one, keyboard and touch affordances, scrolling/virtualization, output drag/drop on either side of a cut, and a second save with the same cuts. Existing single-PDF workflow must remain unchanged.
