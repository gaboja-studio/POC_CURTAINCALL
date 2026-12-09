"""Measure gameplay sleeves. Use 'before --emit' or 'after --emit' to export a standalone
GripStyleFilm.Run script for an editor playing the Fixed Performer Gallery scene."""
import sys
from pathlib import Path

here = Path(__file__).resolve().parent
label = sys.argv[1]
if label not in ("before", "after", "pole", "pole-after"):
    raise ValueError(label)
work = Path("Library/HangingElbowReview")
work.mkdir(parents=True, exist_ok=True)
sections = (here / "unity-elbows.cs").read_text(encoding="utf8")
sections = sections[sections.index("    static readonly float[] Stations"):sections.index("    static Vector3 Ratios")]
source = (here / "grip-style-film.cs").read_text(encoding="utf8")
source = source.replace('Root+(pilot?"pilot":"final")', f'"Library/HangingElbowReview/{label}"')
mount = 0 if label.startswith("pole") else 1
source = source.replace("for(int a=0;a<(pilot?1:4);a++)for(int m=0;m<2;m++)",
                        f"for(int a=1;a<=2;a++)for(int m={mount};m<={mount};m++)")
source = source.replace("var anim=model.Animator;", """var anim=model.Animator;
                    if(f==13 || f==27 || f==36){
                        foreach(var mat in clones.Values)mat.SetFloat("_FixedToon",1);
                        palette.ApplyPalette=false;
                        bool left=!loseLeft;
                        var sleeve=model.GetComponent<PerformerWardrobe>().segments[left?2:3];
                        var arm=new Arm(anim,sleeve,left,false);
                        var scratch=new Mesh();
                        var section=arm.Sample(scratch)[2];
                        Object.Destroy(scratch);
                        float flex=Vector3.Angle(arm.lower.position-arm.upper.position,arm.hand.position-arm.lower.position);
                        File.AppendAllText(dir+"/elbows.csv",FormattableString.Invariant($"{Actors[a]},{f},{left},{flex:F2},{arm.Twist():F2},{section.x*1000:F2},{section.x/arm.native[2].x:F4},{section.z/arm.native[2].z:F4}\\n"));
                        Vector3 front=model.transform.forward;
                        Vector3 side=model.transform.right*(left?-1:1);
                        Frame(shot,brain,arm.lower.position,front+side*.15f,.24f);
                        WriteImage(cam,target,pixels,$"{take}/elbow-front-{f}.png");
                        Frame(shot,brain,arm.lower.position,side+front*.35f,.24f);
                        WriteImage(cam,target,pixels,$"{take}/elbow-side-{f}.png");
                    }""")
source = source.replace("    static int cameraFrame;", sections+"\n    static int cameraFrame;")
dest = work / label
dest.mkdir(exist_ok=True)
(dest / "elbows.csv").write_text("actor,frame,left,bend_deg,twist_deg,thickness_mm,thickness_vs_bind,area_vs_bind\n")
probe = work / "film.cs"
probe.write_text(source, encoding="utf8")
if "--emit" in sys.argv:
    print(probe.resolve())
    sys.exit(0)
sys.path.insert(0, str(Path("Library/ArmsWristReview").resolve()))
from importlib import import_module
import time
unity = import_module("unity-review")
unity.run(unity.film / "Session.cs", "FilmSession.Begin")
try:
    unity.until_play(True)
    unity.run(probe, "GripStyleFilm.Run")
    deadline=time.monotonic()+120
    while not (dest / "done").exists():
        if (dest / "error").exists():
            raise RuntimeError((dest / "error").read_text())
        if time.monotonic()>deadline:
            raise TimeoutError(dest)
        time.sleep(1)
finally:
    unity.run(unity.film / "Session.cs", "FilmSession.Stop")
    unity.until_play(False)
    unity.run(unity.film / "Session.cs", "FilmSession.Restore")
