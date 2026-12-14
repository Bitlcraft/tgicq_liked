/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/tabPack/aolTabScroller.js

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

 File Name:   aolTabScroller.js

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
    this.axis = "y";
    this.contentArea = null;
    this.lastContentAreaVisibleSize = 0;
    this.lastContentSize = 0;
    this.overflowUpdateTimer = null;
    this.contentsChangedTimer = null;
    this.lastContentVisibleSize = 0;
}
component.prototype.easeToBox = function(box)
{
    var contentArea = this.contentArea
    if (contentArea && box)
    {
        var dif = 0;
        var max = 0
        var newPos = 0
        if(this.axis == "y")
        {
            dif     = box.frameY - contentArea.frameY;
            max     = contentArea.overflowHeight - contentArea.contentHeight
            newPos  = dif - contentArea.contentHeight/2;
        }
        else 
        {
            dif     = box.frameX - contentArea.frameX;
            max     = contentArea.overflowWidth - contentArea.contentWidth
            newPos  = dif - contentArea.contentWidth/2;
        }
        if(newPos > max)
        {
            this.easeTo(contentArea, max);
        }
        else if(newPos < 0)
        {
            this.easeTo(contentArea, 0);
        }
        else
        {
            this.easeTo(contentArea, newPos);
        }
    }
}
component.prototype.boxCreated = function()
{
    this.setAxis();
    this.contentArea =  this._gadget.getPartById("contentArea");
    this.updateOverflow();
}
component.prototype.boxDestroyed = function()
{
    if(this.overflowUpdateTimer)
    {
        this.overflowUpdateTimer.cancel();
        this.overflowUpdateTimer = null;
    }
    if(this.contentsChangedTimer)
    {
        this.contentsChangedTimer.cancel();
        this.contentsChangedTimer = null;
    }
}
component.prototype.setAxis = function()
{
    this.axis = this._gadget.getAttribute("axis");
    this.updateUpLeftStyle();
    this.updateDownRightStyle();
}
component.prototype.onPageUp = function()
{
    var box = this.contentArea
    if (box)
    {
        if(this.axis == "y")
        {
            pageHeight = box.contentHeight;
            newPos     = box.scrollOffsetY - pageHeight;
            newPos     = (newPos >= 0) ? newPos : 0;
                    this.easeTo(box, newPos);
        }
        else 
        {
            pageWidth = box.contentWidth;
            newPos     = box.scrollOffsetX - pageWidth;
            newPos     = (newPos >= 0) ? newPos : 0;
                    this.easeTo(box, newPos);
        }
    }
}
component.prototype.onPageDown = function()
{
    var box = this.contentArea
    if (box)
    {
        if(this.axis == "y")
        {
            pageHeight = box.contentHeight;
            newPos     = box.scrollOffsetY + pageHeight;
            newPos     = (newPos <= (box.overflowHeight - box.contentHeight)) ? newPos : box.overflowHeight - box.contentHeight;
                    this.easeTo(box, newPos);
        }
        else 
        {
            pageWidth = box.contentWidth;
            newPos     = box.scrollOffsetX + pageWidth;
            newPos     = (newPos <= (box.overflowWidth - box.contentWidth)) ? newPos : box.overflowWidth - box.contentWidth;
                    this.easeTo(box, newPos);
        }
    }
}
component.prototype.easeTo = function(box, val)
{
    if (box)
    {
        if(this.axis == "y")
        {
            if (val >= 0 && val <= (box.overflowHeight - box.contentHeight))
            {
                box.removeAttribute("scroll_ease", "false");
                box.setAttribute("newOffset", val+'');
                box.setAttribute("scroll_ease", "true");
                this.scene.layout();
            }
        }
        else 
        {
            if (val >= 0 && val <= (box.overflowWidth - box.contentWidth))
            {
                box.removeAttribute("scroll_ease", "false");
                box.setAttribute("newOffset", val+'');
                box.setAttribute("scroll_ease", "true");
                this.scene.layout();
            }
        }
    }
}
component.prototype.mouseOver = function()
{
    if(this._gadget.getAttribute("enableMouseScrolling") == "false")
    {
        return;
    }
    var event = shell.currentEvent;
    if (event)
    {
        var box   = this.contentArea
        if (box)
        {
            if(this.axis == "y")
            {
                var boxY = box.frameY;
                var deltaY = box.boxHeight - box.contentHeight;
                var mouseY = event.frameY - boxY - deltaY;
                var range = box.overflowHeight - box.contentHeight;
                if (range > 0)
                {
                    var percentage = mouseY / box.contentHeight;
                        var scrollTo = parseInt(range * percentage);
                    scrollTo = scrollTo < 0 ? 0 : scrollTo;
                    scrollTo = scrollTo > range ? range : scrollTo;
                    if (Math.abs(scrollTo - box.scrollOffsetY) > 50)
                    {
                        this.easeTo(box, scrollTo);
                    }
                    else
                    {
                        box.setAttribute("scrolling", "true");
                        box.scrollOffsetY = scrollTo;
                        box.setAttribute("scrolling", "false");
                    }
                }
            }
            else 
            {
                var boxX = box.frameX;
                var deltaX = box.boxWidth - box.contentWidth;
                var mouseX = event.frameX - boxX - deltaX;
                var range = box.overflowWidth - box.contentWidth;
                if (range > 0)
                {
                    var percentage = mouseX / box.contentWidth;
                        var scrollTo = parseInt(range * percentage);
                    scrollTo = scrollTo < 0 ? 0 : scrollTo;
                    scrollTo = scrollTo > range ? range : scrollTo;
                    if (Math.abs(scrollTo - box.scrollOffsetX) > 50)
                    {
                        this.easeTo(box, scrollTo);
                    }
                    else
                    {
                        box.setAttribute("scrolling", "true");
                        box.scrollOffsetX = scrollTo;
                        box.setAttribute("scrolling", "false");
                    }
                }
            }
        }
    }
}
component.prototype.scrollerContentsChanged = function()
{
    if(this.contentArea && this.contentArea.overflowed)
    {
        if(!this.contentsChangedTimer)
        {
            this.contentsChangedTimer = shell.serviceManager.basics.timer;
        }
        this.contentsChangedTimer.setForOffset(this, "__forceUpdateOverflowedBoxes", 0);
    }
}
component.prototype.clampScrollOffsets = function()
{
    var contentArea = this.contentArea;
    if(this.axis == "y")
    {
        if (contentArea.scrollOffsetY < 0)
            contentArea.scrollOffsetY = 0;
        else if (contentArea.scrollOffsetY > (contentArea.overflowHeight - contentArea.contentHeight))
            contentArea.scrollOffsetY = contentArea.overflowHeight - contentArea.contentHeight;
    }
    else
    {
        if (contentArea.scrollOffsetX < 0)
            contentArea.scrollOffsetX = 0;
        else if (contentArea.scrollOffsetX > (contentArea.overflowWidth - contentArea.contentWidth))
            contentArea.scrollOffsetX = contentArea.overflowWidth - contentArea.contentWidth;
    }
}
component.prototype.__forceUpdateOverflowedBoxes = function()
{
    this.updateOverflowedBoxes(true);
}
component.prototype.updateOverflowedBoxes = function(forceUpdate)
{
    var contentArea = this.contentArea;
    if(!contentArea) return;
    var mainContainer = this._gadget.getPartById("mainContainer");
    var overflowed = contentArea.getAttribute("overflowed");
    if(overflowed == "false")
    {
        return;
    }
    var contentVisibleSize = 0;
    var contentActualSize = 0;
    var mainContainerSize = 0;
    var contentScrollOffset = 0;
    var pagingButtonsSize = 0;
    var scrollOffsetAttrName = "";
    if(this.axis == "y")
    {
        contentVisibleSize = contentArea.boxHeight;
        contentActualSize = this._gadget.getPartById("contentBox").boxHeight;
        mainContainerSize = mainContainer.boxHeight;
        contentScrollOffset = contentArea.scrollOffsetY;
        pagingButtonsSize = this._gadget.getPartById("upButton").boxHeight + this._gadget.getPartById("downButton").boxHeight;
        scrollOffsetAttrName = "scrollOffsetY";
    }
    else
    {
        contentVisibleSize = contentArea.boxWidth;
        contentActualSize = contentArea.overflowWidth;
        mainContainerSize = mainContainer.boxWidth;
        contentScrollOffset = contentArea.scrollOffsetX;
        pagingButtonsSize = this._gadget.getPartById("upButton").boxWidth + this._gadget.getPartById("downButton").boxWidth;
        scrollOffsetAttrName = "scrollOffsetX";
    }
    if(contentVisibleSize > this.lastContentAreaVisibleSize || forceUpdate)
    {
        if(contentActualSize <= mainContainerSize)
        {
            if(overflowed == "true")
            {
                this.updateOverflow("false");
            }
        }
        else if(this.lastContentVisibleSize > (contentActualSize - contentScrollOffset))
        {
            var newScrollOffset = contentScrollOffset - (contentVisibleSize - (contentActualSize - contentScrollOffset));
            contentArea.setAttribute(scrollOffsetAttrName, newScrollOffset);
        }
    }
    this.lastContentVisibleSize = contentVisibleSize; 
    this.lastContentAreaVisibleSize = mainContainerSize;
}
component.prototype.onOverflowUpdate = function()
{
    var contentArea = this._gadget.getPartById("contentArea");
    var upButton = this._gadget.getPartById("upButton");
    if (this.overflowUpdateTimer == null && contentArea != null && upButton != null && contentArea.overflowed == upButton.collapsed)
    {
        this.overflowUpdateTimer = shell.serviceManager.basics.timer;
        if (this.overflowUpdateTimer)
        {
            this.overflowUpdateTimer.setForOffset(this, "updateOverflow", 0);
        }
    }
}
component.prototype.updateOverflow = function(forcedValue)
{
    this.overflowUpdateTimer = null;
    var contentArea = this._gadget.getPartById("contentArea");
    if(!contentArea) return;
    var upButton = this._gadget.getPartById("upButton");
    var downButton = this._gadget.getPartById("downButton");
    var overflowed = forcedValue ? forcedValue : contentArea.getAttribute("overflowed");
    var permanentButtonDisplay = this._gadget.getAttribute("alwaysDisplayPageButtons");
    var attrToSet = "collapsed";
    var valToSet = false;
    if(overflowed == "false")
    {
        if(this.axis == "y")
        {
            contentArea.setAttribute("scrollOffsetY", "0");
        }
        else
        {
            contentArea.setAttribute("scrollOffsetX", "0");
        }
    }        
    if(overflowed == "false")
    {
        valToSet = true;
    }
    upButton.disabled = valToSet;
    downButton.disabled = valToSet;
    if(permanentButtonDisplay == "false")
    {
        upButton.collapsed = valToSet;
        downButton.collapsed = valToSet;
    }
    else
    {
        upButton.disabled = false;
        downButton.disabled = false;
        upButton.collapsed = false;
        downButton.collapsed = false;
    }
}
component.prototype.onLayout = function()
{
    var contentArea = this.contentArea
    this.updateOverflowedBoxes();
    if (contentArea && contentArea.overflowed )
    {
        this.clampScrollOffsets();
    }
}
component.prototype.updateUpLeftStyle = function()
{
    var iconSrc = "";
    var axis = this.axis;
    if(axis == "y")
    {
        iconSrc = this._gadget.getAttribute("chevronUp");
    }
    else
    {
        iconSrc = this._gadget.getAttribute("chevronLeft");
    }
    this._gadget.getPartById("upButton").setAttribute("axisStyle", axis);
    this._gadget.getPartById("upButton").setAttribute("icon", iconSrc);
}
component.prototype.updateDownRightStyle = function()
{
    var iconSrc = "";
    var axis = this.axis;
    if(axis == "y")
    {
        iconSrc = this._gadget.getAttribute("chevronDown");
    }
    else
    {
        iconSrc = this._gadget.getAttribute("chevronRight");
    }
    this._gadget.getPartById("downButton").setAttribute("axisStyle", axis);
    this._gadget.getPartById("downButton").setAttribute("icon", iconSrc);
}
