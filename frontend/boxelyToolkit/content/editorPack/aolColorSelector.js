/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/editorPack/aolColorSelector.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/
/***************************************************************************

 File Name:   aolColorSelector.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/

function component (_gadget)
{
}
component.prototype.setColor = function(fillColor)
{
    var dest = this._gadget.getAttribute("destColor");
    var box  = this._gadget.parent;
    while (box)
    {
        var val = box.getAttribute(dest);
        if (val)
        {
            box.setAttribute(dest, fillColor);
            box = null;
        }
        if (box)
            box = box.parent;
    }
}
component.prototype.onSetColor = function(forceClose)
{
    var event = shell.currentEvent;
    if (event)
    {
        var fill = event.targetBox.getStyle("fill");
        this.setColor(fill.stringValue);
    }
    if (forceClose)
    {
        this._gadget.parent.opened = false;
    }
}
component.prototype.onClearColor = function()
{
    this.setColor("none");
}
