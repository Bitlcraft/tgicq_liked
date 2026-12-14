/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/menuPack/controlOverflowPane.js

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

 File Name:   controlOverflowPane.js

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
    this.axis = "x";
    this.contentArea = null;
    this.culledBoxes = new Array;
    this.lastContainerSize = -1;
}
component.prototype.boxCreated = function()
{
    this.setAxis();
    this.contentArea =  this._gadget.getPartById("contentArea");
    this.updateSpilloverContents();
}
component.prototype.setAxis = function()
{
    this.axis = this._gadget.getAttribute("axis");
    this.lastContainerSize = -1;
}
component.prototype.refresh = function()
{
    this.updateSpilloverContents();
}
component.prototype.onLayout = function()
{
    this.updateCulledBoxes();
}
component.prototype.onSpilloverPopping = function()
{
    this.updateCulledBoxes();
    var spilloverPopup = this._gadget.getPartById("spilloverPopup");
    var child = spilloverPopup.firstContentChild;
    while(child)
    {
        if(!child.collapsed)
        {
            if(child.tag == "controlOverflowMenu")
            {
                child.borrowPopupChildren();
            }
        }
        child = child.nextSibling;
    }
}
component.prototype.onSpilloverShutting = function()
{
    var spilloverPopup = this._gadget.getPartById("spilloverPopup");
    var child = spilloverPopup.firstContentChild;
    while(child)
    {
        if(!child.collapsed)
        {
            if(child.tag == "controlOverflowMenu")
            {
                child.returnPopupChildren();
            }
        }
        child = child.nextSibling;
    }
}
component.prototype.updateSpilloverContents = function()
{
    var popup = this._gadget.getPartById("spilloverPopup");
    var boxToSelect = null;
    var indexToSelect = -1;
    var parentIsSelectBox = (this._gadget.parent && this._gadget.parent.boxType == "select");
    if(parentIsSelectBox)
    {
        var selectedBox = this._gadget.parent.selectedBox;
        indexToSelect = this._gadget.parent.selectedIndex;
        if(selectedBox && selectedBox.tag == "controlOverflowMenuItem")
        {
            boxToSelect = selectedBox.getReferenceBox();
            selectedBox.setAttribute("selected", "false");
        }
    }
    popup.deleteContentChildren();
    var contentBox = this._gadget.getPartById("contentBox");
    var numItems = contentBox.childCount;
    for(var i=0; i<numItems; i++)
    {
        var srcBox = contentBox.getChildAt(i);
        srcBox.removeAttribute("collapsed", false);
        srcBox.removeAttribute("culled", false);
        if(parentIsSelectBox)
        {
            srcBox.setAttribute("selectableMode", "item");
        }
        var itemToAdd = null;
        if(srcBox.boxType == "control")
        {
            if(srcBox.tag == "aolMenuButton")
            {
                itemToAdd = this.scene.createBox("controlOverflowMenu");
            }
            else
            {
                itemToAdd = this.scene.createBox("controlOverflowMenuItem");
            }
        }
        else if(srcBox.tag == "aolMenuBox") 
        {
            itemToAdd = this.scene.createBox("controlOverflowMenu");
        }
        if(itemToAdd)
        {
            itemToAdd.setControlReference(srcBox);
            itemToAdd.collapsed = true;
        }
        popup.addContentChild(itemToAdd, "descendantPart"); 
    }
    if(boxToSelect)
    {
        this._gadget.parent.selectedBox = boxToSelect;
    }
    else if(indexToSelect >= 0)
    {
        var boxToSelect = this._gadget.parent.getBoxAtRow(indexToSelect);
        if(boxToSelect)
        {
            boxToSelect.setAttribute("selected", "true");
        }
    }
}
component.prototype.updateCulledBoxes = function()
{
    this.culledBoxes = new Array;
    var contentBox = this._gadget.getPartById("contentBox");
    var mainArea = this._gadget.getPartById("mainContainer");
    var spillOverSize = 0;
    var endContainerPoint = 0;
    var numItems = contentBox.childCount;
    if(this.axis == "x")
    {
        for(var i=numItems; i>=0; i--)
        {
            var item = contentBox.getChildAt(i);
            if(!item)
                continue;
            if(this.culledBoxes.length > 0 && (this.lastContainerSize > mainArea.contentWidth))
            {
                spillOverSize = this._gadget.getPartById("spilloverButton").boxWidth;
            }
            endContainerPoint = 0 + mainArea.contentWidth - spillOverSize;
            if( (item.boxX + item.boxWidth) > endContainerPoint && !item.collapsed)
            {
                var bDoSelect = (item.getAttribute("selected") == "true");
                item.setAttribute("culled", "true");
                item.setAttribute("hidden", "true");
                item.setAttribute("selectableMode", "block");
                this.culledBoxes.push(item);
                if(bDoSelect)
                {
                    try
                    {
                        item.spillover.setAttribute("selected", "true");
                    }
                    catch (err)
                    {
                    }
                }
            }
            else
            {
                var bDoSelect = false;
                try
                {
                    bDoSelect = (item.spillover.getAttribute("selected") == "true");
                }
                catch (err)
                {
                }
                item.setAttribute("culled", "false");
                item.setAttribute("hidden", "false");
                item.setAttribute("selectableMode", "item");
                if(bDoSelect)
                {
                    item.setAttribute("selected", "true");
                }
            }
        }
    }
    else
    {
    }
    this._gadget.getPartById("spilloverButton").collapsed = (this.culledBoxes.length == 0);
    this.lastContainerSize = mainArea.contentWidth;
}
component.prototype.createOneWayBinding = function(srcBox, targetBox, srcProperty, targetProperty, sourceTransformer)
{
    var theBinding = targetBox.getDataBinding(targetProperty);
    if(theBinding)
    {
        theBinding.elementSource = srcBox;
        theBinding.path = srcProperty;
        theBinding.bindMethod = "oneWay";
        if(sourceTransformer)
        {
            theBinding.sourceTransformer = sourceTransformer;
        }
        theBinding.connect();
    }
}
