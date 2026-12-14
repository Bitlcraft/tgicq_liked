/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/menuPack/aolMenuBox.js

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

 File Name:   aolMenuBox.js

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
component.prototype.initSelection = function()
{
    var menuPopup = this._gadget.getBoxByTag("menuPopup");
    if(menuPopup)
    {
        menuPopup.firstContentChild;
    }
    var numRows = this._gadget.rowCount;
    if(numRows > 0 && this._gadget.selectedIndex == -1)
    {
        var indexToSelect = 0;
        for(var i=0; i<numRows; i++)
        {
            if(this._gadget.getBoxAtRow(i).selected)
            {
                indexToSelect = i;
                break;
            }
        }
        this._gadget.selectedBox = this._gadget.getBoxAtRow(indexToSelect);
    }
}
