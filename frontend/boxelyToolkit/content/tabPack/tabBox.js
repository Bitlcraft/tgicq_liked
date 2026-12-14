/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/tabPack/tabBox.js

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

 File Name:   tabBox.js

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
component.prototype.constrainIndex = function(selectedIndex, delta, rowCount)
{
    var newIndex = selectedIndex;
    if (newIndex == -1)
        newIndex = 0;
    newIndex += delta;
    if (newIndex >= rowCount)
        newIndex = 0;
    if (newIndex < 0)
        newIndex = rowCount-1;
    return newIndex;
}
component.prototype.moveSelection = function(delta)
{
    var aolTabs = this._gadget.getBoxByTag("aolTabs");
    if (aolTabs && aolTabs.rowCount > 0)
    {
        var originalSelectedBox = aolTabs.selectedBox;        
        var rowCount = aolTabs.rowCount;
        var selectedIndex = this.constrainIndex(aolTabs.selectedIndex, delta, rowCount);
        var child = aolTabs.getBoxAtRow(selectedIndex);
        while (child && child != originalSelectedBox && (child.collapsed == true || child.hidden == true || child.disabled == true ))
        {
            selectedIndex = this.constrainIndex(selectedIndex, delta, rowCount);
            child = aolTabs.getBoxAtRow(selectedIndex);
        }
        if (child && child != originalSelectedBox)
        {
            child.setAttribute("isChanging", true);
            aolTabs.selectedIndex = selectedIndex;
            child.setAttribute("isChanging", false);
        }
    }
}
component.prototype.onNextTab = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        this.moveSelection(1);
        event.stopPropagation();
    }
}
component.prototype.onPrevTab = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        this.moveSelection(-1);
        event.stopPropagation();
    }
}
