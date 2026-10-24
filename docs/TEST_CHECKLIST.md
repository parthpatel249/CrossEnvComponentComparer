# Test checklist (read-only, about 30 minutes)

This checklist confirms the tool works against **your real environments**. The tool only reads. Nothing you do here changes any environment.

For each step, write **OK** or describe what you saw. Screenshots help a lot (Windows key + Shift + S).

---

## 0. Before you start

- [ ] **0.1** XrmToolBox has saved connections to **at least 2 environments**, for example Dev and Test, or Sales and another org.
  - To add one: in XrmToolBox click **Connect** → **New connection** (top of the window), follow the wizard and tick **Save**.
- [ ] **0.2** XrmToolBox is **closed** when the developer installs a new build. Then start it again.

## 1. Opening the tool (store checklist)

- [ ] **1.1** In **Tools**, search for *Cross-Environment Component Comparer*. It shows the blue icon with white and amber bars.
- [ ] **1.2** Open it **without** being connected. It opens without errors.
- [ ] **1.3** Resize the XrmToolBox window. The tool resizes with it and nothing is cut off.

## 2. Environments and groups

- [ ] **2.1** All your saved connections appear under **2. Environments**.
- [ ] **2.2** Tick 2 or more and click **Test**. Each one says ✔ OK and shows a version. *(If a Microsoft sign-in window opens, sign in. That is expected.)*
- [ ] **2.3** Click **Groups…** → **New…** → name it `Prod` → tick your production environment → **Save**. The tree now shows the group.
- [ ] **2.4** Create one more group, for example `Non-prod`. Tick a group name in the tree: all its environments get ticked.
- [ ] **2.5** Close XrmToolBox, start it again and open the tool. Your groups and ticks are still there.
- [ ] **2.6** **Groups…** → **Export…** → save the file. Then **Import…** the same file. No error.

## 3. One comparison per component type

Tick 2 or more environments first. For each row: choose the type, type part of a name in the name box, click **Search…**, pick a component, then click **Compare**.

| # | Type | What to pick | Result (Aligned / Diverged / other) |
|---|---|---|---|
| 3.1 | Form | Table `account`, type Main, search `Account` | |
| 3.2 | View | Table `account`, search `Active` | |
| 3.3 | JavaScript web resource | Search part of a script name you know | |
| 3.4 | Security role | Search `Salesperson` or `Basic User` | |
| 3.5 | Command bar – classic ribbon | Table `account`, leave the id empty (takes 1–3 minutes) | |
| 3.6 | Command bar – modern command | Search any letter, e.g. `a` (may find nothing, which is fine) | |
| 3.7 | Plugin step | Search part of a plugin or table name | |
| 3.8 | Workflow / process | Search part of a process, business rule or flow name | |

For at least one comparison, check:

- [ ] **3.9** While it runs, XrmToolBox stays responsive and the **Environments** tab shows progress for each environment.
- [ ] **3.10** The coloured banner says **ALIGNED** or **DIVERGED**, in words, not just colour.
- [ ] **3.11** **Version groups** lists which environments share each version.
- [ ] **3.12** **Environments** shows *Last modified* and *Modified by* for each environment.

## 4. Differences

Try to find a component that you **know** is different between two environments, for example a script or form changed in Dev but not yet deployed.

- [ ] **4.1** The banner says **DIVERGED**.
- [ ] **4.2** Clicking the second version lists the differences underneath (for example `+ Field`, `~ Function … changed`).
- [ ] **4.3** **Side-by-side…** shows the changed lines in colour. **F8** jumps to the next change.
- [ ] **4.4** **Deployment impact**: pick the source environment (e.g. Dev). Each target shows *No change*, *Will be updated*, *Will be created* or *Unknown*.

**False-difference check (important):** pick a component that you believe is **identical** everywhere (for example a form from a managed Microsoft solution) and compare.

- [ ] **4.5** The result is **ALIGNED**. If it says Diverged, open **Side-by-side…** and screenshot the differences. Then I can teach the tool to ignore that noise.

## 5. Missing components and errors

- [ ] **5.1** Compare something that exists in **only one** environment. The others show **Not found** with guidance, separate from the differences.
- [ ] **5.2** Type a name that does not exist anywhere and click **Compare**. A clear "not found" message appears, not an empty screen.
- [ ] **5.3** Start a comparison and click **Cancel**. It stops cleanly.

## 5b. Several components at once

- [ ] **5b.1** Under **1. Component** choose **Several components**.
- [ ] **5b.2** Type 5–10 names you know, separated by `;`. For example: a form name, a view name, a script name such as `new_/scripts/x.js`, a security role, a process, and one made-up name.
- [ ] **5b.3** Click **Detect types**. Each entry shows the type it was matched to, the made-up name shows *not found*, and a name that matches several things (e.g. `Account`) shows more than one row with the most likely one ticked.
- [ ] **5b.4** Click **Compare all**. The **Results** tab fills one row at a time while XrmToolBox stays usable.
- [ ] **5b.5** **Environment matrix** shows letters per environment. The same letter means the same version.
- [ ] **5b.6** Double-click a component. Its full details open: version groups, side-by-side and deployment impact.
- [ ] **5b.7** **Export → Excel / CSV / HTML** while in this mode. The files contain every component (Excel has Components, Matrix, Environments and Differences sheets).
- [ ] **5b.8** Close and reopen the tool. Your list of names is still there.

## 6. Export

- [ ] **6.1** **Export → Excel**. The file opens in Excel **without a repair warning** and has Summary, Environments, Versions and Differences sheets.
- [ ] **6.2** **Export → CSV**. It opens in Excel.
- [ ] **6.3** **Export → HTML**. It opens in the browser and prints well (Ctrl+P preview).

## 7. Send back

1. Your OK/notes for each step.
2. Screenshots of anything odd.
3. **Help → Open the XrmToolBox log**. Copy the lines that mention *Cross-Environment* or *Comparing* and paste them in the chat.
