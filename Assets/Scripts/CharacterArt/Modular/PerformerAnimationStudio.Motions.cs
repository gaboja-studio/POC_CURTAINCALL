using System;

namespace CurtainCall.CharacterArt
{
    public sealed partial class PerformerAnimationStudio
    {
        enum MotionGroup { All, Basic, Tightrope, Cannon, Item }
        static readonly string[] GroupLabels={"전체","기본","외줄","대포","도구"};
        MotionGroup browserGroup;
        MotionGroup[] groups;
        string[] labels;

        void IndexMotions()
        {
            groups=new MotionGroup[motions.Length];
            labels=new string[motions.Length];
            for(int i=0;i<motions.Length;i++)
            {
                var m=motions[i];
                int suffix=m.name.LastIndexOf("_Cut",StringComparison.Ordinal);
                string family=suffix<0?m.name:m.name.Substring(0,suffix);
                groups[i]=GroupFor(family);
                string loss=m.lostParts>0?" · 절단 "+m.lostParts:"";
                string layer=m.layer==0?"":" / "+m.layerName;
                labels[i]=DisplayName(family)+loss+layer;
            }
        }

        static MotionGroup GroupFor(string family)
        {
            if(family.StartsWith("Item",StringComparison.Ordinal))return MotionGroup.Item;
            return family switch
            {
                "Tightrope" or "RopeHang" or "RopeLift" or "RopePull" => MotionGroup.Tightrope,
                "CannonLoaded" or "CannonRise" or "FlightApex" or "PanicFall" or "Flying" or
                "TrampolineRise" or "FlightLand" or "TrampolineCarry" or "CarryJump" => MotionGroup.Cannon,
                _ => MotionGroup.Basic
            };
        }

        static string DisplayName(string family) => family switch
        {
            "Idle"=>"대기", "Walk"=>"걷기", "Run"=>"달리기", "Crouch"=>"웅크리기",
            "CrouchWalk"=>"웅크려 걷기", "JumpStart"=>"점프 시작", "JumpLoop"=>"공중 자세",
            "JumpLand"=>"점프 착지", "Fall"=>"낙하", "Death"=>"사망", "Crawl"=>"기어가기",
            "Hanging"=>"매달리기", "Carrying"=>"운반", "Tightrope"=>"외줄 걷기",
            "RopeHang"=>"줄에 매달리기", "RopePull"=>"동료 끌어올리기", "RopeLift"=>"구조받기",
            "CannonLoaded"=>"대포 탑승", "CannonRise"=>"발사 상승", "Flying"=>"비행",
            "FlightApex"=>"비행 정점", "PanicFall"=>"공중 추락", "FlightLand"=>"비행 착지",
            "TrampolineRise"=>"트램펄린 반동", "TrampolineCarry"=>"트램펄린 운반", "CarryJump"=>"운반 중 점프",
            "ItemStrike"=>"도구 휘두르기", "ItemAim"=>"도구 조준", "ItemPull"=>"도구 당기기",
            "ItemManipulate"=>"도구 조작", "ItemHold"=>"도구 들기", "ItemEquip"=>"도구 장착",
            "ItemStow"=>"도구 수납", "ItemCrawl"=>"도구 들고 기어가기", _=>family
        };

        bool InGroup(int i,MotionGroup group)=>group==MotionGroup.All || groups[i]==group;

        int AdjacentMotion(int index,int direction,MotionGroup group)
        {
            for(int n=0;n<motions.Length;n++)
            {
                index=(index+direction+motions.Length)%motions.Length;
                if(InGroup(index,group))return index;
            }
            throw new InvalidOperationException("Empty motion group "+group);
        }

        void StartBrowserSequence()
        {
            for(int i=0;i<actors.Length;i++)if(Applies(i))
            {
                var track=tracks[i];
                track.sequenceGroup=browserGroup;
                if(!InGroup(track.index,browserGroup))Begin(i,AdjacentMotion(-1,1,browserGroup));
                track.sequence=true;
                track.paused=false;
            }
        }
    }
}
