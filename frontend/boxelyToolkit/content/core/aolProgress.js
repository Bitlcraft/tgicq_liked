/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/core/aolProgress.js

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

 File Name:   aolProgress.js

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
    this.gStrokeBox = null;
    this.gNumeratorBox = null;
}
component.prototype.onPresented = function()
{
    this.gStrokeBox = this._gadget.getPartById("numeratorStroke");
    this.gNumeratorBox = this._gadget.getPartById("numeratorContainer");
    this.onSetValue();
    if (this.gStrokeBox)
        this.gStrokeBox.collapsed = false;
    if (this.gNumeratorBox)
        this.gNumeratorBox.collapsed = false;
}
component.prototype.onSetValue = function()
{
    var value = this._gadget.getAttribute("value");
    this.setValue(value);
}
component.prototype.setValue = function(value)
{
    if (this.gStrokeBox && this.gNumeratorBox)
    {
        var min = this._gadget.getAttribute("min");
        var max = this._gadget.getAttribute("max");
        var range = max - min;
        var percent = ((value-min) / range) * 100.0;
        this.gStrokeBox.setStyle("width", percent.toFixed() + "%");
        this.gNumeratorBox.setStyle("width", percent.toFixed() + "%");
    }
}
