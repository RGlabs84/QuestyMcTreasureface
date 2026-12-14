# The mark above a quest giver's head: what it has to say

> **Direction reversed 2026-12-13 by the owner's choice "API replaces the hooks":** Peons & Peasants reads the marks from
> `QuestMod.QuestingQuestAPI.MarkFor` (`docs\QUESTINGQUEST-API.md`); this mod no longer sets `MarkerFor` or calls `AddMarkSource`.
> The three states and who may see them, below, still hold.

2026-12-13, for whoever draws it in Peons & Peasants 0.1.2 (the owner's answer to f02: "Peons & Peasants draws it"). This
mod does not draw it and does not change Peons & Peasants. The note is written so the mark can be drawn without knowing
anything about quests.

## What exists today (0.1.1)

`PeonsPeasants.PeonsNpcs.MarkerFor` is a `Func<string, int>`: given a townsperson's id, it answers a number. Its default
answers 0. Nothing reads it yet (`Npcs\PeonsNpcs.cs:80-81` in the reference copy). This mod will set it. That is all the
contract there is, and 0.1.2 can draw from it without any change to the member.

## The three states

| Value | Means, for THE LOCAL PLAYER | When it applies |
|:--|:--|:--|
| 0 | nothing | this person has nothing for this player right now, or the plugging-in mod is absent |
| 1 | an offer | this person has something this player may take now |
| 2 | ready | this player can finish something here: come and hand it in |
| 3 | in progress | this player has taken something from this person and is not done; nothing to do here yet |

Any other value is to be drawn as 0. When more than one is true for a person, the mod that answers has already chosen:
ready over offer over in progress. The drawer never has to decide.

## Who may see it

- **It is personal.** The answer is for the player whose game asks. Two players looking at the same person can see
  different marks, and that is right. Nothing about it is sent between machines by Peons & Peasants: each client asks on
  its own.
- A dedicated server never asks: it has no local player and draws nothing.

## How it is asked, so it stays cheap

- The answer is a lookup in a small table the plugging-in mod keeps; it is safe to call once per visible person several
  times a second, and it never blocks. It can still be wrong for a moment after something changes (a quest just taken):
  ask again every half second or so for the people on screen and the mark corrects itself.
- The call may throw if another mod's handler is broken: guard it, as `PeonsNpcs` already guards its other hooks, and draw
  nothing.
- **One small addition would help, and is not required:** a public static method on `PeonsNpcs` that a mod calls when its
  answers have changed (for example `MarkersChanged()`), so marks can update at once instead of on the next poll.

## What the drawer decides, not this mod

How it looks (three shapes, or one shape in three colours: that is art, and goes through the owner's art steps), how far
away it shows, whether it shows through walls, how it sits above a person who is walking, and that it hides with the HUD.

## What shows before 0.1.2 exists

No mark. This mod sets the hover line under the person's name ("Has work for you", and the like) through `HoverExtra`,
which 0.1.1 already shows. A joint check of drawn marks is NOT ASSESSED until 0.1.2 exists.

---

# Answered 2026-12-13: the mark surface the Peons & Peasants worker fixed for 0.1.2

Relayed by the lead (that worker's local commit `2ca0f42`, not released). **A design in a local commit:** this mod's side is
tested against a stub with these exact names, and the joint check with a real 0.1.2 is NOT ASSESSED until it exists. All of
it is additive; `MarkerFor` is untouched. Where this section and the note above differ, this section wins.

In `PeonsPeasants.PeonsNpcs`:

```csharp
public static Func<string, int> MarkerFor;                       // the unchanged 0.1.1 field; in 0.1.2 it is read on each client
public static void MarkersChanged();                             // "my answers changed": everyone in range is asked again next frame
public static void AddMarkSource(Func<string, int> source);      // one more source beside MarkerFor; twice does nothing; null ignored
public static void RemoveMarkSource(Func<string, int> source);   // the same delegate instance
public const int MarkNone = 0, MarkOffer = 1, MarkReady = 2, MarkInProgress = 3;
```

- **Two sources for one person:** ready over an offer over in progress over none, across sources.
- **How it is asked:** on a client only, never on a dedicated server; every 0.5 s for each townsperson this client has
  built within the local player's Mark Distance (default 30 m, 5 to 60), and at once after `MarkersChanged()`. The argument
  is the person's stable id, the same string as `NpcRef.Id`.
- **A bad answer:** outside 1 to 3 draws nothing. One that throws draws nothing, is logged once, and after 5 throws that
  delegate is asked no more this session.

## What this mod does with it

1. **With `AddMarkSource` present** (found by reflection: Peons & Peasants is optional here, and 0.1.1 has only the field):
   add this mod's one delegate as a source, keep the instance, and remove it when the world ends.
2. **On 0.1.1,** where the method is absent and nothing draws anyway: set `MarkerFor`, and only if nobody else holds it.
   With 0.1.2, a mod that sets the field while another holds it replaces that mod; this mod is never that mod.
3. **`MarkersChanged()`** is called, when it exists, each time the server's markers for this player change.
4. **The delegate** is a lookup in the table the server's last answer filled; it never throws and never blocks.
5. **Tests:** offline, against a stub with these exact names: `AddMarkSource` used when present; the field set on a stub of
   0.1.1 only when empty; a second mod's field left alone; `MarkersChanged` called on a change; the source removed at the
   world's end.
