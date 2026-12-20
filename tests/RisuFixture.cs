using System;
using System.Windows.Forms;
class RisuFixture
{
    [STAThread] static void Main(){using(var form=new Form{Text="RisuAI lifecycle fixture",ShowInTaskbar=true})Application.Run(form);}
}
