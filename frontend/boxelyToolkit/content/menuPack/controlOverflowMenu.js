/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/menuPack/controlOverflowMenu.js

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

 File Name:   controlOverflowMenu.js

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

function component(_gadget)
{
    this.m_referenceControl = null;
    this.m_referencePopup = null;
}
component.prototype.setControlReference = function(control)
{
    this.m_referenceControl = control;
    if(!control)
        return;
    this.m_referencePopup = control.getBoxByTag("menuPopup");
    this.m_referenceControl.addDOMObject("spillover", this._gadget);
    this.createBinding(control, "id", "id", null, "oneWay");
    this.createBinding(control, "label", "label", null, "oneWay");
    this.createBinding(control, "value", "value", null, "oneWay");
    this.createBinding(control, "icon", "icon", null, "oneWay");
    this.createBinding(control, "disabled", "disabled", null, "oneWay");
    this.createBinding(control, "context", "context", null, "oneWay");
    this.createBinding(control, "collapsed", "collapsed", null, "oneWay");
    this.createBinding(control, "culled", "collapsed", "toolkit:not", "oneWay");
}
component.prototype.borrowPopupChildren = function()
{
    var popup = this._gadget.getPartById("popup");
    popup.deleteContentChildren();
    if(this.m_referencePopup)
    {
        var contentChild = this.m_referencePopup.firstContentChild;
        while(contentChild)
        {
            var clonedChild = contentChild.clone(true);
            if(clonedChild)
            {
                popup.addContentChild(clonedChild);
            }
            contentChild = contentChild.nextSibling;
        }
    }
}
component.prototype.returnPopupChildren = function()
{
    var popup = this._gadget.getPartById("popup");
    popup.deleteContentChildren();
}
component.prototype.createBinding = function(srcBox, srcProperty, targetProperty, sourceTransformer, bindMethod)
{
    var theBinding = this._gadget.getDataBinding(targetProperty);
    if(theBinding)
    {
        theBinding.elementSource = srcBox;
        theBinding.path = srcProperty;
        theBinding.bindMethod = bindMethod;
        if(sourceTransformer)
        {
            theBinding.sourceTransformer = sourceTransformer;
        }
        theBinding.connect();
    }
}
component.prototype.onDestroyed = function()
{
    if(this.m_referenceControl)
    {
        this.m_referenceControl.removeDOMObject("spillover");
        this.m_referenceControl = null;
        this.m_referencePopup = null;
    }
}
component.prototype.getReferenceBox = function()
{
    return this.m_referenceControl;
}
