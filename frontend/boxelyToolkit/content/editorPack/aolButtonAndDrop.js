/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/editorPack/aolButtonAndDrop.js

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

 File Name:   aolButtonAndDrop.js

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
component.prototype.clearStroke = function()
{
    if ( this._gadget )
    {
        this._gadget.setAttribute("showHover", "false");
    }
}
component.prototype.onButtonAndDropCreated = function()
{
    this.clearStroke();
}
component.prototype.onHover = function()
{
    if ( this._gadget )
    {
        this._gadget.setAttribute("showHover", "true");
    }
}
component.prototype.onEndHover = function()
{
    var boxEvent = shell.currentEvent;
    var mX = boxEvent.screenX;
    var mY = boxEvent.screenY;
    if (this._gadget)
    {
        var x1 = this._gadget.screenX;
        var y1 = this._gadget.screenY;
        var x2 = x1 + this._gadget.boxWidth;
        var y2 = y1 + this._gadget.boxHeight;
        if ((mX <= x1) || (mX >= x2) ||  (mY <= y1) || (mY >= y2))
        {
            this.clearStroke();
        }
    }
}
component.prototype.onFilterCommand = function()
{
    var boxEvent = shell.currentEvent;
    var button = this._gadget.getPartById("button");
    if (button.tag != boxEvent.targetBox.tag)
    {
        boxEvent.stopPropagation();
    }
}
component.prototype.onFilterClick = function()
{
    var boxEvent = shell.currentEvent;
    var button = this._gadget.getPartById("button");
    if (button.tag != boxEvent.targetBox.tag)
    {
        boxEvent.stopPropagation();
    }
}
component.prototype.onNoIcons = function()
{
    this._gadget.setAttribute("showHover", "false");
}
