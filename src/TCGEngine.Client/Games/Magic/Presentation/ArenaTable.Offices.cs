// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

public partial class ArenaTable
{
    private Node3D? _offices;
    private readonly Node3D?[] _officeSeats = new Node3D?[6];
    private readonly string?[] _displayedDungeons = new string?[6];

    private void ApplyOffices(PlayerView view, IReadOnlyList<TableSeat> seats, int count)
    {
        for (int i=0; i<_officeSeats.Length; ++i) {
            var seat=_officeSeats[i];
            if (i>=count || !_confluencePresentation) { seat?.Hide(); continue; }
            bool duel=count==2;
            var owner=duel ? (i==0 ? view.Viewer : view.Players.First(p=>p.Id!=view.Viewer).Id) : seats[i].Player;
            var player=view.Players.First(p=>p.Id==owner);
            int Value(string key)=>!player.HasLost && player.Resources.TryGetValue(key,out var v) ? v : 0;
            bool crown=Value(PlayerMonuments.Crown)==1, lantern=Value(PlayerMonuments.Lantern)==1;
            // The dungeon this player is inside (any of the four), from their public resources.
            int dungeonKind=Value(DungeonRules.CurrentKey), dungeonRoom=0;
            if(dungeonKind is >=1 and <=4) dungeonRoom=Value(DungeonRules.RoomKeyOf((DungeonRules.DungeonKind)dungeonKind));
            else { int undercityRoom=Value(PlayerMonuments.Room); if(undercityRoom is >=1 and <=9) { dungeonKind=1; dungeonRoom=undercityRoom; } }
            if(dungeonRoom<1) dungeonRoom=0;
            if(!crown && !lantern && dungeonRoom==0) { seat?.Hide(); continue; }
            if (_offices==null) { _offices=new Node3D {Name="SeatOffices"}; AddChild(_offices); }
            if (seat==null) { seat=new Node3D {Name=$"Seat{i}"}; _offices.AddChild(seat); _officeSeats[i]=seat; }
            float yaw=duel ? (i==0?0:MathF.PI) : seats[i].Yaw;
            // Place the gallery on a clear shoulder rather than on the card lanes or seat die.
            var pt=TableGeometry.FromSeatLocal(default,new(duel ? -4.8f : -3.1f,duel ? 5.44f : TableGeometry.Apothem(count)+1.52f),yaw);
            seat.Position=new(pt.X,.18f,pt.Y); seat.Rotation=new(0,yaw,0); seat.Show();
            seat.Scale=Vector3.One*(duel?1f:1.76f);
            void Set(string name,string motif,bool show,float x) {
                var mesh=seat.GetNodeOrNull<Node3D>(name);
                if(mesh==null && show) { mesh=EmblemMonumentArt.Build(motif); mesh.Name=name; seat.AddChild(mesh); }
                if(mesh==null) return;
                mesh.Visible=show; mesh.Position=new(x,0,0); mesh.Scale=Vector3.One*.98f;
            }
            Set("Crown","crown",crown,-.88f); Set("Lantern","lantern",lantern,.88f);
            var map=seat.GetNodeOrNull<Node3D>("Dungeon");
            var dungeonKey=$"{dungeonKind}:{dungeonRoom}";
            if(dungeonRoom>0 && (map==null || _displayedDungeons[i]!=dungeonKey)) {
                if(map!=null) { seat.RemoveChild(map); map.QueueFree(); }
                map=DungeonRelief.Cast((DungeonRules.DungeonKind)dungeonKind,dungeonRoom); seat.AddChild(map); _displayedDungeons[i]=dungeonKey;
            }
            if(map!=null) { map.Visible=dungeonRoom!=0; map.Position=new(.88f,.02f,-.89f); }
        }
        if(_offices!=null) _offices.Visible=count>=2 && _confluencePresentation;
    }
}
