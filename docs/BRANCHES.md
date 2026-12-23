# Branches: what to keep, what to delete

Measured on 2026-12-23 against `master` (e0ddcc89, 2026-04-04) with `git rev-list --left-right --count master...<branch>`. Nothing was deleted or pushed: each line waits for the owner's decision.

| Branch | Where | Ahead of master | Behind | Last commit | Content | Proposal |
|---|---|---|---|---|---|---|
| `agent/v2.1.3` | local | 67 | 0 | 2026-12-23 | Unity 6000.7 and the repair of the card effects | **merge** into `master` first, then delete |
| `agent/v2.2` | local | 84 and more, this table included | 0 | 2026-12-23 | `agent/v2.1.3`, the Contre cards in play, the tutorial and card detail fixes | **merge** after `agent/v2.1.3`, then delete |
| `Contre` | local and GitHub | 2 | 0 | 2026-12-15 | the first work on the Contre cards; an ancestor of `agent/v2.2` | **delete** once `agent/v2.2` is in `master` |
| `update-6.7` | local | 7 | 0 | 2026-12-16 | the upgrade to Unity 6000.7; an ancestor of `agent/v2.1.3` | **delete** once `agent/v2.1.3` is in `master` |
| `Design` | local | 2 | 0 | 2026-05-21 | the update to Unity 6.4, already in the history of `agent/v2.1.3` and replaced there by 6000.7; the two documents on the summon videos, copied into `agent/v2.2` | **delete** once `agent/v2.2` is in `master` |
| `ChangeCardDesign` | GitHub | 3 | 690 | 2023-03-05 | a card drawn from its parts (see below) | **keep** until the new card look of v2.3 is done, then delete |
| `multiplayer` | GitHub | 1 | 763 | 2022-04-30 | the Mirror library and a first online screen, 1077 files | **delete**: online play (v3.0) starts from scratch; a tag keeps it readable |
| `AutomaticTesting` | GitHub | 3 | 777 | 2022-03-02 | the Unium library, replaced by the Unity test suites | **delete** |
| `refactor` | GitHub | 0 | 754 | 2022-06-18 | nothing that `master` does not have | **delete** |
| `update-6.4` | local | not measured | not measured | not measured | not in the copy used for this table | **to check by the owner** |
| `online-multiplayer` | local | 0 on 2026-12-06, not measured again | not measured | not measured | no commit of its own; see the stash below | **to check by the owner**, then delete |

## What ChangeCardDesign holds for v2.3

- `Assets/Images/card/image/`: 136 illustrations without their frame, one per card, numbered. `master` only has whole card pictures.
- `Assets/Images/card/background/`: 5 backgrounds, one per type of card.
- `Assets/Images/card/stars/`: whole, half and quarter stars, for the attack and for the defense.
- `Assets/Images/card/families.png`: the families.
- `Assets/Scripts/Cards/CardImageBuilder.cs` (726 lines): puts these parts together. Written before the current architecture: read it, do not merge it.

The images weigh 36 MB. Take the files one by one (`git checkout origin/ChangeCardDesign -- "<file>"`) and never merge the branch: it also changes every card and the game scene of 2023.

## The stash "WIP on online-multiplayer"

The page of v3.0 refers to a `git stash` with this name, in the owner's repository. Deleting the branch does not delete it; `git stash drop` and `git stash clear` do. To keep it for good, give it a branch, from a clean working tree:

```bash
git stash list                                       # find its number
git branch online-multiplayer-wip "stash@{<number>}" # the stash stays in the list too
```

## Commands for the owner

To run in the owner's repository, where GitHub is `origin`. `git branch -d` refuses to delete a branch that is not merged: that is the safety, do not replace it with `-D` except where written.

```bash
# 1. Once agent/v2.1.3 and agent/v2.2 are in master
git switch master
git branch -d update-6.7 agent/v2.1.3 agent/v2.2 Contre
git branch -D Design                      # -D: its documents were copied, not merged
git push origin --delete Contre

# 2. Old branches on GitHub, at any time
git fetch origin
git tag archive/multiplayer origin/multiplayer   # optional: keeps it readable
git push origin archive/multiplayer
git push origin --delete multiplayer AutomaticTesting refactor

# 3. To check first: these print the commits master does not have
git log --oneline master..update-6.4
git log --oneline master..online-multiplayer
git branch -d update-6.4 online-multiplayer      # after the stash above is safe

# 4. After v2.3
git push origin --delete ChangeCardDesign
```
