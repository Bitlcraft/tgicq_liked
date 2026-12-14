/****************************************************************************

 File Name:   aolTabScroller.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2004-2006 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

****************************************************************************/


function component (_gadget)
{
    this.axis = "y";
    this.contentArea = null;
    this.timer = null;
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
            newPos  = Math.abs(contentArea.frameY - box.frameY - contentArea.scrollOffsetY);
            if (newPos + contentArea.contentHeight > contentArea.overflowHeight)
                newPos = contentArea.overflowHeight - contentArea.contentHeight;

        }
        else 
        {
            newPos  = Math.abs(contentArea.frameX - box.frameX - contentArea.scrollOffsetX);
            if (newPos + contentArea.contentWidth > contentArea.overflowWidth)
                newPos = contentArea.overflowWidth - contentArea.contentWidth;
        }
        this.easeTo(contentArea, newPos);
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
    if(this.timer)
    {
        this.timer.cancel();
        this.timer = null;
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
                    
//            this._gadget.setAttribute("blinkLeft","false");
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
                    
//            this._gadget.setAttribute("blinkRight","false");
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
component.prototype.onOverflowUpdate = function()
{
    var attributeName = shell.currentEvent.attributeName;
    if(attributeName == "overflowed")
    {
        var contentArea = this._gadget.getPartById("contentArea");
        var upButton = this._gadget.getPartById("upButton");
        if (this.timer == null && contentArea != null && upButton != null && contentArea.overflowed == upButton.collapsed)
        {
            this.timer = shell.serviceManager.basics.timer;
            if (this.timer)
            {
                this.timer.setForOffset(this, "updateOverflow", 1);
            }
        }
    }
}
component.prototype.updateOverflow = function()
{
    this.timer = null;
    if(!this._gadget.getPartById("contentArea")) return;
    if (appUtils.accScreenReader)
    {
        this._gadget.getPartById("upButton").collapsed = true;
        this._gadget.getPartById("downButton").collapsed = true;
    }
    else
    {
        var overflowed = this._gadget.getPartById("contentArea").getAttribute("overflowed");
        var permanentButtonDisplay = this._gadget.getAttribute("alwaysDisplayPageButtons");
        var attrToSet = "collapsed";
        var valToSet = false;
        if(overflowed == "false")
        {
            valToSet = true;
        }
        this._gadget.getPartById("upButton").disabled = valToSet;
        this._gadget.getPartById("downButton").disabled = valToSet;
        if(permanentButtonDisplay == "false")
        {
            this._gadget.getPartById("upButton").collapsed = valToSet;
            this._gadget.getPartById("downButton").collapsed = valToSet;
        }
        else
        {
            this._gadget.getPartById("upButton").disabled = false;
            this._gadget.getPartById("downButton").disabled = false;
            this._gadget.getPartById("upButton").collapsed = false;
            this._gadget.getPartById("downButton").collapsed = false;
        }
    }
}
component.prototype.onLayout = function()
{
    var contentArea = this.contentArea
    if (contentArea && contentArea.overflowed )
    {
        if(this.axis == "y")
        {
            if (contentArea.scrollOffsetY < 0)
                contentArea.scrollOffsetY = 0;
            if (contentArea.scrollOffsetY > (contentArea.overflowHeight - contentArea.contentHeight))
                contentArea.scrollOffsetY = contentArea.overflowHeight - contentArea.contentHeight;
        }
        else
        {
            if (contentArea.scrollOffsetX < 0)
                contentArea.scrollOffsetX = 0;
            if (contentArea.scrollOffsetX > (contentArea.overflowWidth - contentArea.contentWidth))
                contentArea.scrollOffsetX = contentArea.overflowWidth - contentArea.contentWidth;
        }
    }
}
component.prototype.updateUpLeftStyle = function()
{
    var iconSrc = "";
    var blinkSrc = "";
    var blink = "";
    var axis = this.axis;
    
    if(axis == "y")
    {
        iconSrc = this._gadget.getAttribute("chevronUp");
        blink = this._gadget.getAttribute("blinkUp");
    }
    else
    {
        iconSrc = this._gadget.getAttribute("chevronLeft");
        blink = this._gadget.getAttribute("blinkLeft");
    }
    blinkSrc = this._gadget.getAttribute("blinkLeftSrc");
    
    if (blink == "true")
         iconSrc = blinkSrc
    
    this._gadget.getPartById("upButton").setAttribute("axisStyle", axis);
    this._gadget.getPartById("upButton").setAttribute("icon", iconSrc);
    
}
component.prototype.updateDownRightStyle = function()
{
    var iconSrc = "";
    var blinkSrc = "";
    var blink = "";
    var axis = this.axis;
    
    if(axis == "y")
    {
        iconSrc = this._gadget.getAttribute("chevronDown");
        blink = this._gadget.getAttribute("blinkDown");
    }
    else
    {
        iconSrc = this._gadget.getAttribute("chevronRight");
        blink = this._gadget.getAttribute("blinkRight");
    }
    blinkSrc = this._gadget.getAttribute("blinkRightSrc");
    
    if (blink == "true")
        iconSrc = blinkSrc
        
    this._gadget.getPartById("downButton").setAttribute("axisStyle", axis);
    this._gadget.getPartById("downButton").setAttribute("icon", iconSrc);
}
