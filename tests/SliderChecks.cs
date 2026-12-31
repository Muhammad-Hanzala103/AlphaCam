using AlphaCam;
using System.Drawing;
using System.Windows.Forms;

static class SliderChecks {
    public static void Run(Action<bool,string> check){
        var ids=Enumerable.Range(0,Effects.Dials.Length)
            .Where(i=>Effects.Dials[i].Options==null && Effects.Dials[i].Max-Effects.Dials[i].Min>1).ToArray();
        check(ids.SequenceEqual(SliderGuide.All.Keys.Order()),"each numeric slider has a guide");
        foreach(int i in ids){
            var dial=Effects.Dials[i];
            var guide=SliderGuide.All[i];
            using var row=new SliderRow(i,dial.Value,_=>throw new Exception("Echoed PC edit"),()=>{});
            row.CreateControl();
            var track=row.Controls.OfType<TrackBar>().Single();
            var labels=row.Controls.OfType<Label>().ToArray();
            if(track.AccessibleName!=dial.Name || guide.Hint.Length<15 || labels.Length!=5)
                throw new Exception("Missing slider description for "+dial.Name);
            foreach(int width in new[]{427,520}){
                row.Width=width;
                foreach(int n in new[]{dial.Min,dial.Value,dial.Max}){
                    row.Sync(n);
                    if(track.Value!=n || !labels.Any(x=>x.Text==dial.Name) || !labels.Any(x=>x.Text==guide.Hint)
                        || !labels.Any(x=>x.TextAlign==ContentAlignment.MiddleRight && x.Text==guide.Format(n) && x.Top<track.Top))
                        throw new Exception("Incorrect slider readout for "+dial.Name);
                    foreach(var label in labels){
                        Size size=TextRenderer.MeasureText(label.Text,label.Font);
                        if(!row.ClientRectangle.Contains(label.Bounds) || label.Width<size.Width || label.Height<size.Height ||
                            row.Controls.Cast<Control>().Any(c=>c!=label && c.Bounds.IntersectsWith(label.Bounds)))
                            throw new Exception($"Clipped label {label.Text} needs {size}, available {label.Bounds}");
                    }
                }
            }
        }
        check(SliderGuide.All[13].Format(125)=="125%" && SliderGuide.All[21].Format(-80)=="Off" &&
            SliderGuide.All[20].Format(-6)=="-6 dB","slider values, units and off state");
        check(ids.Length==37,"all 37 slider titles, hints, bounds and live values at two widths");
    }
}
