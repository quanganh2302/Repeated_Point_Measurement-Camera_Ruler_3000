// Copyright 2019-2024 SICK AG. All rights reserved.
#pragma once

#include "ComponentMemory.h"
#include "IComponent.h"
#include "Image.h"

namespace genistream { namespace frame {

/**
 * This is a concrete implementation of the \ref IComponent interface which can
 * be used to build components within \ref Region%s.
 *
 * There are public functions within this class, not exposed in the \ref
 * IComponent interface, for building. Instances are created with, e.g., \ref
 * Region::addComponent(ComponentId).
 */
#ifdef SWIG
class Component : public IComponent
#else
class Component : public IComponent,
                  public std::enable_shared_from_this<Component>
#endif
{
public:
  /** Sets the width. */
  std::shared_ptr<Component> width(size_t width);
  /** Sets the delivered height. */
  std::shared_ptr<Component> deliveredHeight(size_t deliveredHeight);
  /** Sets the configured height. */
  std::shared_ptr<Component> configuredHeight(size_t configuredHeight);
  /** Sets the \ref CoordinateSystem. */
  std::shared_ptr<Component> coordinateSystem(CoordinateSystem system);

  /**
   * Adds a channel, corresponding to a GenTL buffer part, e.g., A or C for the
   * uncalibrated AC format. For non-planar pixel formats a single channel
   * should be added when creating a component.
   *
   * The data pointed to will only be referred by the Component, i.e., it will
   * not deallocate the associated memory.
   *
   * \incubating We consider changing this to pass data as `void*`.
   */
  std::shared_ptr<Component> addReferringChannel(
    PixelFormat format,
    uint8_t * data,
    std::shared_ptr<gentlcpp::IBufferPart> part = nullptr);


  /**
   * Adds a channel, e.g., A or C for the uncalibrated AC format. For non-planar
   * pixel formats a single channel should be added when creating a component.
   *
   * The Component object will allocate memory for the data and deallocate it
   * when the object is destroyed.
   *
   * \param format the pixel format of the data in the channel
   * \param data data to be moved into the component, typically allocated with
   *        \ref ComponentMemory::allocate()
   * \incubating
   */
  std::shared_ptr<Component> addOwningChannel(PixelFormat format,
                                              ComponentMemory && data);

  /**
   * Adds a channel, e.g., A or C for the uncalibrated AC format. For non-planar
   * pixel formats a single channel should be added when creating a component.
   *
   * The Component object will take ownership of the data pointed to, i.e., it
   * will deallocate the associated memory when the object is destroyed.
   *
   * \note The data must be allocated as an array of `uint8_t` since it will be
   *       deleted as such.
   * \deprecated Prefer using the version of the function that takes a \ref
   *             ComponentMemory rvalue reference.
   */
  AVOID std::shared_ptr<Component> addOwningChannel(PixelFormat format,
                                                    uint8_t * data);

  /**
   * Adds a channel, e.g., A or C for the uncalibrated AC format. For non-planar
   * pixel formats a single channel should be added when creating a component.
   *
   * The Component object allocates the channel data of size derived from given
   * pixel count and given pixel format. The component owns the data, i.e., it
   * will deallocate the associated memory when the object is destroyed.
   *
   * If no pixel count argument is provided, the pixel count will be derived
   * from this Component's width and configured height. If any of those values
   * are zero, i.e., likely yet not configured, a exception will be thrown.
   *
   * \param format the pixel format of the data in the channel.
   * \param pixelCount optional explicit size in pixel count, not bytes, of the
   *        channel data to be allocated internally in the component.
   * \throw GenIStreamException if \p pixelCount is not explicitly provided and
   *        can not be derived from Component width and configured height.
   * \incubating
   */
  std::shared_ptr<Component> addOwningChannel(PixelFormat format,
                                              size_t pixelCount = SIZE_MAX);

  ComponentId getId() const override;
  RegionId getRegionId() const override;
  PixelFormat getPixelFormat() const override;
  PixelFormat getChannelPixelFormat(size_t channel) const override;
  size_t getWidth() const override;
  size_t getDeliveredHeight() const override;
  size_t getConfiguredHeight() const override;

  uint8_t* getData(size_t channel = 0) const override;
  size_t getDeliveredDataSize() const override;
  size_t getConfiguredDataSize() const override;

  size_t getStride() const override;
  size_t getBitsPerPixel() const override;

  const CoordinateSystem& getCoordinateSystem() const override;
  double getYResolution() const override;

  size_t getNumberOfChannels() const override;

  AVOID std::weak_ptr<gentlcpp::IBufferPart> getBufferPart(size_t channel = 0)
    const override;

  double getValue(size_t x, size_t y, size_t channel = 0) const override;
  Point getPoint(size_t x,
                 size_t y,
                 double missingDataValue =
                   std::numeric_limits<double>::signaling_NaN()) const override;

  std::shared_ptr<IComponent> copy() const override;
  std::shared_ptr<IComponent> copyUnpacked() const override;
  std::shared_ptr<IComponent> copyTransformed(
    double missingDataValue = std::numeric_limits<double>::signaling_NaN())
    const override;
  std::shared_ptr<Image> createCopiedImage(size_t channel = 0) const override;
  std::shared_ptr<Image> createReferringImage(size_t channel = 0)
    const override;

  void logTo(std::ostream & s, size_t indentLevel) const override;

  /**
   * Create empty \ref Component with given \ref RegionId and \ref ComponentId.
   *
   * \incubating
   * \internal
   */
  static std::shared_ptr<Component> create(RegionId regionId,
                                           ComponentId componentId);

  /**
   * Create a \ref Component by deep copying an \ref IComponent, including
   * copying all image data.
   */
  static std::shared_ptr<Component> createCopyFrom(
    std::shared_ptr<const IComponent> other);

private:
  friend class Region;
  friend class ComponentTest;
  Component(RegionId regionId, ComponentId componentId);

  Image::CoordinateInfo createCoordinateInfo(size_t channel) const;
  void throwIfChannelOutOfRange(size_t channel) const;
  std::shared_ptr<Component> addChannel(
    PixelFormat format,
    ComponentMemory && data,
    std::shared_ptr<gentlcpp::IBufferPart> part);
  static std::shared_ptr<Component> concatenate(
    const ConstComponentList& components);

private:
  RegionId mRegionId;
  ComponentId mComponentId;

  std::vector<PixelFormat> mPixelFormats;
  size_t mWidth;
  size_t mDeliveredHeight;
  size_t mConfiguredHeight;
  CoordinateSystem mSystem;
  std::vector<ComponentMemory> mData;
  std::vector<std::weak_ptr<gentlcpp::IBufferPart>> mBufferParts;

// To allow implementing the deprecated getBufferPart() function
#pragma warning(suppress : 4996)
};

}}
