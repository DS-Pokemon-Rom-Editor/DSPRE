using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using global::Avalonia.Controls;
using global::Avalonia.Platform.Storage;
using DSPRE.Avalonia;
using DSPRE.Avalonia.Gl;
using DSPRE.Editors;
using DSPRE.Resources;
using DSPRE.Models;
using DSPRE.ROMFiles;
using LibNDSFormats.NSBMD;
using LibNDSFormats.NSBTX;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        // A step holds every loaded map's parts, the area and the event moves waiting for Save.
        private sealed class MapPart
        {
            public MapFile Map;
            public byte[] Permissions, Buildings, Model, Terrain, Sound;
            public BdhcBuild.Piece[] Plates;
            public NSBMD Parsed;
            public bool CellDirty;
        }

        private sealed class MapStep
        {
            public MapPart[] Maps;
            public byte[] Packs;
            public (int header, int cellX, int cellY, int map)[] Copies;
            public int[] CellMaps;
            public (int File, EventMove[] Moves)[] Moves;

            public bool SameAs(MapStep o) => SameMapsAs(o) && Packs.AsSpan().SequenceEqual(o.Packs);

            public bool SameMapsAs(MapStep o) =>
                Maps.Length == o.Maps.Length
                && Maps.Zip(o.Maps).All(p => ReferenceEquals(p.First.Map, p.Second.Map)
                    && p.First.Permissions.AsSpan().SequenceEqual(p.Second.Permissions)
                    && p.First.Buildings.AsSpan().SequenceEqual(p.Second.Buildings)
                    && ReferenceEquals(p.First.Model, p.Second.Model) && ReferenceEquals(p.First.Terrain, p.Second.Terrain)
                    && ReferenceEquals(p.First.Sound, p.Second.Sound) && p.First.Plates.SequenceEqual(p.Second.Plates))
                && Copies.SequenceEqual(o.Copies)
                && Moves.Sum(m => m.Moves.Length) == o.Moves.Sum(m => m.Moves.Length);
        }

        private readonly UndoHistory<MapStep> _history = new UndoHistory<MapStep>(100);
        private MapStep _lastStep, _strokeStart;
        private DateTime _lastStepAt = DateTime.MinValue;
        private bool _inStroke, _strokeCaptured;
        private bool _applyingStep;

        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;
        public void Undo() { if (!CanUndo) return; ForgetWalkWarning(); ApplyStep(_history.Undo()); }
        public void Redo() { if (!CanRedo) return; ForgetWalkWarning(); ApplyStep(_history.Redo()); }
        private void RaiseUndo() { OnPropertyChanged(nameof(CanUndo)); OnPropertyChanged(nameof(CanRedo)); }

        private MapStep TakeStep()
        {
            List<(MapFile Map, bool Dirty)> parts = IsHeaderView
                ? _headerCells.Where(c => c.Map != null).GroupBy(c => c.Map).Select(g => (g.Key, g.Any(c => c.Dirty))).ToList()
                : new List<(MapFile Map, bool Dirty)> { (_map, false) };
            return new MapStep
            {
                Maps = parts.Where(p => p.Map != null).Select(p => new MapPart
                {
                    Map = p.Map, Permissions = p.Map.CollisionsToByteArray(), Buildings = p.Map.BuildingsToByteArray(),
                    Model = p.Map.MapModelData, Parsed = p.Map.MapModel, Terrain = p.Map.Bdhc, Sound = p.Map.Bgs, CellDirty = p.Dirty,
                    Plates = (p.Map.KeptPlates ?? new List<BdhcBuild.Piece>()).ToArray(),
                }).ToArray(),
                Packs = _staged.Take(),
                Copies = _copies.ToArray(),
                CellMaps = _headerCells.Select(c => c.MapIndex).ToArray(),
                Moves = _eventMoves.Select(kv => (kv.Key, kv.Value.ToArray())).ToArray(),
            };
        }

        private void ResetUndo()
        {
            _lastStep = TakeStep();
            _history.Reset(_lastStep);
            _lastStepAt = DateTime.MinValue;
            RaiseUndo();
        }

        // A file dropped from the store may leave only map edits that match the last save.
        private void SettleAfterForget()
        {
            RecordUndo();
            if (_staged.IsDirty || _history.Saved is not MapStep saved || !saved.SameMapsAs(_lastStep)) return;
            SetClean();
        }

        private void DropUndoPast(bool unsavedAnyway = false)
        {
            bool unsaved = _history.IsDirty || unsavedAnyway;
            _lastStep = TakeStep();
            if (unsaved) { _history.Capture(_lastStep); _history.ForgetPast(); }
            else _history.Reset(_lastStep);
            _lastStepAt = DateTime.MinValue;
            RaiseUndo();
        }

        private void RecordUndo()
        {
            if (_applyingStep || _lastStep == null) return;
            MapStep now = TakeStep();
            if (now.SameAs(_lastStep)) return;
            // A different set of loaded maps is a new history, not a step.
            if (now.Maps.Length != _lastStep.Maps.Length || now.Maps.Zip(_lastStep.Maps).Any(p => !ReferenceEquals(p.First.Map, p.Second.Map)))
            {
                ResetUndo();
                return;
            }
            bool burst = (_inStroke && _strokeCaptured) || (DateTime.UtcNow - _lastStepAt).TotalMilliseconds < 500;
            _history.Capture(now, burst);
            _strokeCaptured |= _inStroke;
            _lastStep = now;
            _lastStepAt = DateTime.UtcNow;
            RaiseUndo();
        }

        private void RestoreCopies(MapStep step)
        {
            _copies.Clear();
            _copies.AddRange(step.Copies);
            if (step.CellMaps.Length != _headerCells.Count) return;
            for (int i = 0; i < _headerCells.Count; i++)
            {
                _headerCells[i].MapIndex = step.CellMaps[i];
                if (i < HeaderMapNames.Count) HeaderMapNames[i] = CellName(_headerCells[i]);
            }
            _kept.Clear();
        }

        // A model the walking heights don't match lets the player walk on ground no longer drawn.
        private void TakeBackStroke()
        {
            if (_strokeStart == null) { RecordUndo(); return; }
            _lastStep = TakeStep();
            ApplyStep(_strokeStart);
            if (_strokeCaptured) { _history.Undo(); _history.Capture(_strokeStart, coalesce: true); }
            if (_dirty != _history.IsDirty) { _dirty = _history.IsDirty; OnPropertyChanged(nameof(HasUnsavedChanges)); }
            RaiseUndo();
        }

        private Action OutsideNow()
        {
            byte[] packs = _staged.Take();
            (int File, EventMove[] Moves)[] moves = _eventMoves.Select(kv => (kv.Key, kv.Value.ToArray())).ToArray();
            return () => { PutBackPacks(packs); PutBackMoves(moves); };
        }

        private void PutBackPacks(byte[] packs)
        {
            if (packs.AsSpan().SequenceEqual(_staged.Take())) return;
            _staged.Restore(packs);
            ForgetCopiedTextures();
            if (_area != null) { _area = AreaInStore(_areaId); SyncTilesetsToArea(); RaiseArea(); }
            SyncMapNames();
        }

        private void PutBackMoves((int File, EventMove[] Moves)[] moves)
        {
            _eventsToSave.Clear();
            _eventMoves.Clear();
            foreach ((int file, EventMove[] kept) in moves) _eventMoves[file] = kept.ToList();
            _kept.Clear();
            _walks = null;
        }

        private void ApplyStep(MapStep step)
        {
            _placed.Clear();
            _applyingStep = true;
            try
            {
                foreach (MapPart part in step.Maps)
                {
                    MapFile map = part.Map;
                    map.ImportPermissions(part.Permissions);
                    map.ImportBuildings(part.Buildings);
                    // The model and terrain windows edit these too; only what this history recorded goes back.
                    MapPart known = _lastStep?.Maps.FirstOrDefault(p => ReferenceEquals(p.Map, map));
                    if (known == null || ReferenceEquals(map.MapModelData, known.Model)) { map.MapModelData = part.Model; map.MapModel = part.Parsed; }
                    if (known == null || ReferenceEquals(map.Bdhc, known.Terrain)) map.Bdhc = part.Terrain;
                    if (known == null || ReferenceEquals(map.Bgs, known.Sound)) map.Bgs = part.Sound;
                    map.KeptPlates = part.Plates.ToList();

                    // A map this step changes must be written again, even when undo goes back past a save.
                    bool changed = known == null
                        || !known.Permissions.AsSpan().SequenceEqual(part.Permissions) || !known.Buildings.AsSpan().SequenceEqual(part.Buildings)
                        || !ReferenceEquals(known.Model, part.Model) || !ReferenceEquals(known.Terrain, part.Terrain) || !ReferenceEquals(known.Sound, part.Sound)
                        || !known.Plates.SequenceEqual(part.Plates);
                    foreach (HeaderMapCell cell in _headerCells.Where(c => ReferenceEquals(c.Map, map))) cell.Dirty = part.CellDirty || changed;
                }
                PutBackPacks(step.Packs);
                if (!step.Copies.SequenceEqual(_copies)) RestoreCopies(step);
                PutBackMoves(step.Moves);

                _lastStep = step;
                _lastStepAt = DateTime.MinValue;
                if (_dirty != _history.IsDirty) { _dirty = _history.IsDirty; OnPropertyChanged(nameof(HasUnsavedChanges)); }
                int keepBuilding = _selectedBuildingIndex;
                RefreshBuildings();
                // Rebuilding the list drops its selection; stay on the building being edited.
                if (keepBuilding >= 0 && keepBuilding < Buildings.Count) { SelectedBuildingIndex = -1; SelectedBuildingIndex = keepBuilding; }
                OnPropertyChanged(nameof(Collisions));
                OnPropertyChanged(nameof(Types));
                RaiseArea();
                RebuildPreview();
            }
            finally { _applyingStep = false; }
            RaiseUndo();
        }
    }
}
