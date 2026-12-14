/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/editorPack/aolTextColorButton.js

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

 File Name:   aolTextColorButton.js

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
component.prototype.onMouseDown = function()
{
    var boxEvent = shell.currentEvent;
    var leftSide = this._gadget.getPartById("textSampleArea");
    var textColorDropBox = this._gadget.getPartById("textColorDropBox");
    if ((textColorDropBox.collapsed) || (boxEvent.boxX >= leftSide.boxWidth))
    {
        this._gadget.setAttribute("popup", "_child");
    }
    else
    {
        this._gadget.removeAttribute("popup", false);
    }
}
