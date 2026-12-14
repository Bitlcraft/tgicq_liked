/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/tabPack/aolTabPanels.js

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

 File Name:   aolTabPanels.js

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
component.prototype.onConstructed = function()
{
    var parent = this.GetTabBoxParent(this._gadget);
    if (parent)
    {
        var aolTabs = parent.getBoxByTag("aolTabs");
        if(aolTabs)
        {
            var binding = this._gadget.getDataBinding("topIndex");
            if (binding)
            {
                binding.elementSource = aolTabs;
                binding.path             = "cursorIndex";
                binding.bindMethod       = "twoWay";
                binding.connect();
            }
        }
    }
}
component.prototype.GetTabBoxParent = function(box)
{
    var tabBox = null;
    while (box && box != this.scene.rootBox)
    {
        if (box.tag == "tabBox")
        {
            tabBox = box;
            break;
        }
        box = box.parent;
    }
    return tabBox;
}
