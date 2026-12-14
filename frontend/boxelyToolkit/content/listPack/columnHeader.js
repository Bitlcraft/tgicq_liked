/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/listPack/columnHeader.js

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

 File Name:   columnHeader.js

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
    this.gadgetWasCreated = false;
}
component.prototype.onInitialized = function()
{
    this._gadget.setupColumnBoxes();
    this.gadgetWasCreated = true;
}
component.prototype.onChildCollapsed = function()
{
    if (this.gadgetWasCreated)
    {
        this._gadget.setupColumnBoxes();
    }
}
component.prototype.setupColumnBoxes = function()
{
    var lastChildIndex = 0;
    for (var i= 0; i < this._gadget.childCount; i++)
    {
        var colBox = this._gadget.getChildAt(i);
        if (colBox && !colBox.collapsed)
        {
            lastChildIndex = i;
        }
    }
    for (var i= 0; i < this._gadget.childCount; i++)
    {
        var colBox = this._gadget.getChildAt(i);
        if (colBox && !colBox.collapsed)
        {
            var splitterBox = colBox.lastChild;
            if (splitterBox && splitterBox.boxType == "handle")
            {
                splitterBox.referenceBox = this._gadget;
                splitterBox.target = colBox;
                if (colBox.nextSibling)
                {
                    var rightChild = colBox.nextSibling;
                    var index = i;
                    while (rightChild && rightChild.collapsed && index < this._gadget.childCount)
                    {
                        rightChild = rightChild.nextSibling;
                        index++;
                    }
                    splitterBox.next = rightChild;
                }
                splitterBox.collapsed = false;
                if (i == lastChildIndex)
                {
                    splitterBox.collapsed = true;
                }
            }
        }
    }
}
